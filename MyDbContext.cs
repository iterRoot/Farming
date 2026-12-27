using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using KamnttraApi.Core;
using KamnttraApi.Modules.Integration.StoreWebhook;

namespace KamnttraApi
{
    public class MyDbContext : DbContext
    {
        // Told about saved changes the online store shows (items, store-warehouse stock) — see
        // ERP/Module/Integration/StoreWebhook. Null where the context is built without DI.
        private readonly StoreChangeSignal? _storeSignal;

        public MyDbContext(DbContextOptions<MyDbContext> options, StoreChangeSignal? storeSignal = null) : base(options)
        {
            _storeSignal = storeSignal;
        }

        // ── Journal-number lock ───────────────────────────────────────
        // Journal numbers are 'highest + 1'. Two postings at once read the same highest and the second one
        // failed on the unique index. JournalEntryNumberService.Next takes this lock first so numbers are handed
        // out one at a time. Inside a transaction it's an xact lock, released at commit or rollback (so a
        // rolled-back posting leaves no gap). Outside one it's a session lock on this context's own connection,
        // released after the next save, or when the context is disposed.
        private const long JournalNumberLockKey = 0x4A524E4E4F; // "JRNNO"
        private bool _holdsJournalLock;

        public void LockJournalNumbering()
        {
            if (Database.CurrentTransaction != null)
            {
                Database.ExecuteSqlRaw($"SELECT pg_advisory_xact_lock({JournalNumberLockKey})");
                return;
            }
            if (_holdsJournalLock) return;
            Database.OpenConnection();                       // keep one connection so the session lock stays ours
            Database.ExecuteSqlRaw($"SELECT pg_advisory_lock({JournalNumberLockKey})");
            _holdsJournalLock = true;
        }

        private void ReleaseJournalLock()
        {
            if (!_holdsJournalLock) return;
            _holdsJournalLock = false;
            try { Database.ExecuteSqlRaw($"SELECT pg_advisory_unlock({JournalNumberLockKey})"); }
            finally { Database.CloseConnection(); }
        }

        public override void Dispose() { try { ReleaseJournalLock(); } catch { /* connection already gone: the server drops the lock */ } base.Dispose(); }

        // Folds any Chart-of-Accounts balance impact of this call's
        // JournalEntry/JournalEntryLine changes into the same atomic write
        // — see Core/GLBalanceSync.cs.
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            DocumentTotalsGuard.Apply(this);      // refuses invoices whose total doesn't match their lines — Core/DocumentTotalsGuard.cs
            DocumentLedgerGuard.Apply(this);      // voids a deleted document's journal entry first — Core/DocumentLedgerGuard.cs
            GLBalanceSync.ApplyPendingDeltas(this);
            var storeCodes = StoreChangeDetector.Collect(this, _storeSignal);   // read before the save resets entry states
            try
            {
                ColumnLengthGuard.Apply(this);    // text longer than its column → 400, not a database error — Core/ColumnLengthGuard.cs
                var saved = base.SaveChanges(acceptAllChangesOnSuccess);
                _storeSignal?.Raise(storeCodes);  // only once the save went through
                return saved;
            }
            finally { ReleaseJournalLock(); }
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            DocumentTotalsGuard.Apply(this);
            DocumentLedgerGuard.Apply(this);
            GLBalanceSync.ApplyPendingDeltas(this);
            var storeCodes = StoreChangeDetector.Collect(this, _storeSignal);
            try
            {
                ColumnLengthGuard.Apply(this);
                var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
                _storeSignal?.Raise(storeCodes);
                return saved;
            }
            finally { ReleaseJournalLock(); }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Disable cascade delete
            var relationships = modelBuilder.Model.GetEntityTypes()
                .SelectMany(e => e.GetForeignKeys());
            foreach (var r in relationships)
            {
                r.DeleteBehavior = DeleteBehavior.NoAction;
            }

            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

            // Apply all IEntityTypeConfiguration automatically
            modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

            const string prefix = "KamnttraApi.Modules";
            var baseType = typeof(Entity);

            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic)
                .ToArray();

            var types = assemblies
                .SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null)!; }
                })
                .Where(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    baseType.IsAssignableFrom(t) &&
                    t.Namespace != null &&
                    t.Namespace.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();

            foreach (var type in types)
            {
                if (modelBuilder.Model.FindEntityType(type) == null)
                {
                    modelBuilder.Entity(type);
                }
            }

            base.OnModelCreating(modelBuilder);
        }
    }

    public static class DatabaseInjection
    {
        // DB_CONNECTION (hosted deploys) wins over ConnectionStrings:DefaultConnection (user-secrets in
        // development). There is deliberately no built-in fallback: a connection string carries a password.
        public static void AddDatabase(this IServiceCollection service, IConfiguration configuration)
        {
            var dbConnection = Environment.GetEnvironmentVariable("DB_CONNECTION");
            if (string.IsNullOrWhiteSpace(dbConnection))
            {
                dbConnection = configuration.GetConnectionString("DefaultConnection");

                // Database:Name swaps only the database in the development connection string, so a branch can
                // use its own database without a password in the repository. DB_CONNECTION is never changed.
                var database = configuration["Database:Name"];
                if (!string.IsNullOrWhiteSpace(database) && !string.IsNullOrWhiteSpace(dbConnection))
                    dbConnection = new Npgsql.NpgsqlConnectionStringBuilder(dbConnection) { Database = database }.ConnectionString;
            }
            if (string.IsNullOrWhiteSpace(dbConnection))
                throw new InvalidOperationException(
                    "No database connection configured. Set the DB_CONNECTION environment variable, or for development run: " +
                    "dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"Host=...;Port=5432;Database=...;Username=...;Password=...\"");
            service.AddDbContext<MyDbContext>(options =>
            {
                options.UseNpgsql(dbConnection);
            });
        }
    }
}