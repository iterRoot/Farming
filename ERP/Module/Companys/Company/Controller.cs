using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using KamnttraApi.Core;
// using KamnttraApi.Services;

namespace KamnttraApi.Modules.Company;

public class CompanyController : MyController
{
	private readonly IMapper _mapper;
	private readonly ICompanyRepository _repository;
	private readonly MyDbContext _db;
	// private readonly ICloudStorageSingletonService _service;

	public CompanyController(
		ICompanyRepository repository,
		IMapper mapper,
		MyDbContext db
		// ICloudStorageSingletonService service
	)
	{
		_mapper = mapper;
		_repository = repository;
		_db = db;
		// _service = service;
	}

	// ═══════════════════════════════════════════════════════════
	// COMPANY DETAILS — singleton
	// The Company Details screen edits "the" company, so these two
	// endpoints read/write the single record and create it on first save.
	// ═══════════════════════════════════════════════════════════

	// ── GET /Company/Details ───────────────────────────────────
	[HttpGet("Details")]
	public IActionResult GetDetails()
	{
		var item = ChosenCompany();
		// Nothing saved yet → return an empty shell so the form still loads
		return Ok(item == null ? new CompanyDetailsDto() : ToDto(item));
	}

	// ── PUT /Company/Details ───────────────────────────────────
	[HttpPut("Details")]
	public IActionResult SaveDetails([FromBody] CompanyDetailsDto dto)
	{
		if (dto == null) return BadRequest("No company details supplied.");

		var name = (dto.Local?.CompanyName ?? "").Trim();
		if (name.Length == 0) return BadRequest("Company Name is required.");

		var item = ChosenCompany();
		var isNew = item == null;

		// Renaming this company must not collide with another one.
		var clash = DuplicateError(name, null, item?.Id ?? 0);
		if (clash != null) return Conflict(clash);

		if (isNew) item = new Company { Name = name, CreatedAt = DateTime.UtcNow, InActive = false };

		ApplyDto(item!, dto);
		item!.Name = name;                       // keep the legacy summary field in step

		if (isNew) _repository.Add(item);
		else { item.UpdatedAt = DateTime.UtcNow; _repository.Update(item); }

		_repository.Commit();
		return Ok(ToDto(item));
	}

	// The company the user picked on Choose/Create Company. The frontend sends its id in the
	// X-Company-Id header; with no header, or an id that no longer exists, the first company is used.
	private Company? ChosenCompany()
	{
		if (Request.Headers.TryGetValue("X-Company-Id", out var raw) && int.TryParse(raw.ToString(), out var id))
		{
			var picked = _repository.GetSingle(e => e.Id == id);
			if (picked != null) return picked;
		}
		return _repository.GetAll().OrderBy(x => x.Id).FirstOrDefault();
	}

	// Returns an error message when the name / short name already belongs to
	// another company (trimmed, case-insensitive), otherwise null.
	// exceptId = the company being edited, so it never clashes with itself (0 = none).
	private string? DuplicateError(string? name, string? shortName, int exceptId)
	{
		var n = (name ?? "").Trim().ToLower();
		var s = (shortName ?? "").Trim().ToLower();

		if (n.Length > 0 && _repository.Existed(c => c.Id != exceptId && c.Name.ToLower() == n))
			return $"A company named '{name!.Trim()}' already exists.";

		if (s.Length > 0 && _repository.Existed(c => c.Id != exceptId && c.ShortName != null && c.ShortName.ToLower() == s))
			return $"Short name '{shortName!.Trim()}' is already used by another company.";

		return null;
	}

	// ── mapping helpers ────────────────────────────────────────
	private static CompanyDetailsDto ToDto(Company c) => new()
	{
		Id = c.Id,
		Local = new CompanyLanguageBlock
		{
			CompanyName = c.LocalCompanyName ?? c.Name, Street = c.LocalStreet, StreetNo = c.LocalStreetNo,
			Block = c.LocalBlock, BuildingFloorRoom = c.LocalBuildingFloorRoom, City = c.LocalCity,
			Postcode = c.LocalPostcode, County = c.LocalCounty, State = c.LocalState,
			CountryRegion = c.LocalCountryRegion, InternetAddress = c.LocalInternetAddress,
			PrintingHeader = c.LocalPrintingHeader, ActiveManager = c.LocalActiveManager,
			AliasName = c.LocalAliasName, Fax = c.LocalFax, Email = c.LocalEmail, Gln = c.LocalGln,
		},
		Foreign = new CompanyLanguageBlock
		{
			CompanyName = c.ForeignCompanyName, Street = c.ForeignStreet, StreetNo = c.ForeignStreetNo,
			Block = c.ForeignBlock, BuildingFloorRoom = c.ForeignBuildingFloorRoom, City = c.ForeignCity,
			Postcode = c.ForeignPostcode, County = c.ForeignCounty, State = c.ForeignState,
			CountryRegion = c.ForeignCountryRegion, InternetAddress = c.ForeignInternetAddress,
			PrintingHeader = c.ForeignPrintingHeader, ActiveManager = c.ForeignActiveManager,
			AliasName = c.ForeignAliasName, Fax = c.ForeignFax, Email = c.ForeignEmail, Gln = c.ForeignGln,
		},
		Accounting = new CompanyAccountingBlock
		{
			TaxOffice = c.TaxOffice, VatNumber1 = c.VatNumber1, VatNumber2 = c.VatNumber2,
			VatNumber3 = c.VatNumber3, CompanyRegNo = c.CompanyRegNo,
			CompanyTaxRate = c.CompanyTaxRate.ToString("0.00"),
			ExemptionNumber = c.ExemptionNumber, TaxDeductionNumber = c.TaxDeductionNumber,
			TaxOfficial = c.TaxOfficial, UseDeferredTax = c.UseDeferredTax,
			ApplyExchangeRateOnDeferredTax = c.ApplyExchangeRateOnDeferredTax,
			TaxRateDetermination = c.TaxRateDetermination, Holidays = c.Holidays,
			ExtendedTaxReporting = c.ExtendedTaxReporting, EoriNumber = c.EoriNumber,
			AllowExternalTaxCalculationOnAR = c.AllowExternalTaxCalculationOnAR,
		},
		BasicInit = new CompanyBasicInitBlock
		{
			ChartOfAccountsTemplate = c.ChartOfAccountsTemplate, LocalCurrency = c.LocalCurrency,
			SystemCurrency = c.SystemCurrency, DefaultAccountCurrency = c.DefaultAccountCurrency,
			DisplayCreditBalanceNegative = c.DisplayCreditBalanceNegative,
			UseSegmentationAccounts = c.UseSegmentationAccounts,
			AllowNegativeReversalPosting = c.AllowNegativeReversalPosting,
			PermitMoreThanOneDocumentType = c.PermitMoreThanOneDocumentType,
			MultiLanguageSupport = c.MultiLanguageSupport, UseContinuousStock = c.UseContinuousStock,
			ItemGroupsValuationMethod = c.ItemGroupsValuationMethod,
			ManageItemCostPerWarehouse = c.ManageItemCostPerWarehouse,
			UsePurchaseAccountsPosting = c.UsePurchaseAccountsPosting,
			AllowStockReleaseWithoutItemCost = c.AllowStockReleaseWithoutItemCost,
			ManageSerialBatchCostBy = c.ManageSerialBatchCostBy,
			EnableSeparateNetGrossPrice = c.EnableSeparateNetGrossPrice,
			OrderingParty = c.OrderingParty, DefaultBankCountry = c.DefaultBankCountry,
			DefaultBank = c.DefaultBank, DefaultAccountNo = c.DefaultAccountNo,
			DefaultBranch = c.DefaultBranch,
			InstallBankStatementProcessing = c.InstallBankStatementProcessing,
			EnableFixedAssets = c.EnableFixedAssets, CalculateDepreciationBy = c.CalculateDepreciationBy,
			EnableMultipleBranches = c.EnableMultipleBranches,
			MaskCreditCardNumber = c.MaskCreditCardNumber,
			EnableAdvancedGLDetermination = c.EnableAdvancedGLDetermination,
			AllowAnyAccountTypeForRevenue = c.AllowAnyAccountTypeForRevenue,
			EnableProjectManagement = c.EnableProjectManagement,
			EnablePersonalDataProtection = c.EnablePersonalDataProtection,
			TermsAndConditionsFile = c.TermsAndConditionsFile,
		},
	};

	private static void ApplyDto(Company c, CompanyDetailsDto d)
	{
		var l = d.Local ?? new(); var fg = d.Foreign ?? new();
		var a = d.Accounting ?? new(); var b = d.BasicInit ?? new();

		c.LocalCompanyName = l.CompanyName; c.LocalStreet = l.Street; c.LocalStreetNo = l.StreetNo;
		c.LocalBlock = l.Block; c.LocalBuildingFloorRoom = l.BuildingFloorRoom; c.LocalCity = l.City;
		c.LocalPostcode = l.Postcode; c.LocalCounty = l.County; c.LocalState = l.State;
		c.LocalCountryRegion = l.CountryRegion; c.LocalInternetAddress = l.InternetAddress;
		c.LocalPrintingHeader = l.PrintingHeader; c.LocalActiveManager = l.ActiveManager;
		c.LocalAliasName = l.AliasName; c.LocalFax = l.Fax; c.LocalEmail = l.Email; c.LocalGln = l.Gln;

		c.ForeignCompanyName = fg.CompanyName; c.ForeignStreet = fg.Street; c.ForeignStreetNo = fg.StreetNo;
		c.ForeignBlock = fg.Block; c.ForeignBuildingFloorRoom = fg.BuildingFloorRoom; c.ForeignCity = fg.City;
		c.ForeignPostcode = fg.Postcode; c.ForeignCounty = fg.County; c.ForeignState = fg.State;
		c.ForeignCountryRegion = fg.CountryRegion; c.ForeignInternetAddress = fg.InternetAddress;
		c.ForeignPrintingHeader = fg.PrintingHeader; c.ForeignActiveManager = fg.ActiveManager;
		c.ForeignAliasName = fg.AliasName; c.ForeignFax = fg.Fax; c.ForeignEmail = fg.Email; c.ForeignGln = fg.Gln;

		c.TaxOffice = a.TaxOffice; c.VatNumber1 = a.VatNumber1; c.VatNumber2 = a.VatNumber2;
		c.VatNumber3 = a.VatNumber3; c.CompanyRegNo = a.CompanyRegNo;
		c.CompanyTaxRate = decimal.TryParse(a.CompanyTaxRate, out var rate) ? rate : 0m;
		c.ExemptionNumber = a.ExemptionNumber; c.TaxDeductionNumber = a.TaxDeductionNumber;
		c.TaxOfficial = a.TaxOfficial; c.UseDeferredTax = a.UseDeferredTax;
		c.ApplyExchangeRateOnDeferredTax = a.ApplyExchangeRateOnDeferredTax;
		c.TaxRateDetermination = a.TaxRateDetermination; c.Holidays = a.Holidays;
		c.ExtendedTaxReporting = a.ExtendedTaxReporting; c.EoriNumber = a.EoriNumber;
		c.AllowExternalTaxCalculationOnAR = a.AllowExternalTaxCalculationOnAR;

		c.ChartOfAccountsTemplate = b.ChartOfAccountsTemplate; c.LocalCurrency = b.LocalCurrency;
		c.SystemCurrency = b.SystemCurrency; c.DefaultAccountCurrency = b.DefaultAccountCurrency;
		c.DisplayCreditBalanceNegative = b.DisplayCreditBalanceNegative;
		c.UseSegmentationAccounts = b.UseSegmentationAccounts;
		c.AllowNegativeReversalPosting = b.AllowNegativeReversalPosting;
		c.PermitMoreThanOneDocumentType = b.PermitMoreThanOneDocumentType;
		c.MultiLanguageSupport = b.MultiLanguageSupport; c.UseContinuousStock = b.UseContinuousStock;
		c.ItemGroupsValuationMethod = b.ItemGroupsValuationMethod;
		c.ManageItemCostPerWarehouse = b.ManageItemCostPerWarehouse;
		c.UsePurchaseAccountsPosting = b.UsePurchaseAccountsPosting;
		c.AllowStockReleaseWithoutItemCost = b.AllowStockReleaseWithoutItemCost;
		c.ManageSerialBatchCostBy = b.ManageSerialBatchCostBy;
		c.EnableSeparateNetGrossPrice = b.EnableSeparateNetGrossPrice;
		c.OrderingParty = b.OrderingParty; c.DefaultBankCountry = b.DefaultBankCountry;
		c.DefaultBank = b.DefaultBank; c.DefaultAccountNo = b.DefaultAccountNo;
		c.DefaultBranch = b.DefaultBranch;
		c.InstallBankStatementProcessing = b.InstallBankStatementProcessing;
		c.EnableFixedAssets = b.EnableFixedAssets; c.CalculateDepreciationBy = b.CalculateDepreciationBy;
		c.EnableMultipleBranches = b.EnableMultipleBranches;
		c.MaskCreditCardNumber = b.MaskCreditCardNumber;
		c.EnableAdvancedGLDetermination = b.EnableAdvancedGLDetermination;
		c.AllowAnyAccountTypeForRevenue = b.AllowAnyAccountTypeForRevenue;
		c.EnableProjectManagement = b.EnableProjectManagement;
		c.EnablePersonalDataProtection = b.EnablePersonalDataProtection;
		c.TermsAndConditionsFile = b.TermsAndConditionsFile;
	}


	[HttpGet]
	public IActionResult Gets()
	{
		var iQueryable = _repository.GetAll();
		var results = _mapper.ProjectTo<CompanyListResponse>(iQueryable).ToList();

		return Ok(results);
	}

	[HttpGet("{id:int}")]
	public IActionResult Get(int id)
	{
		var item = _repository.GetSingle(e => e.Id == id);
		if (item == null)
		{
			return NotFound($"Item not found: {id}");
		}
		var result = _mapper.Map<CompanyDetailResponse>(item);
		return Ok(result);
	}

	[HttpPost]
	public async Task<IActionResult> Insert([FromForm] CompanyInsertRequest request)
	{
		request.Name = (request.Name ?? "").Trim();
		request.ShortName = string.IsNullOrWhiteSpace(request.ShortName) ? null : request.ShortName.Trim();
		if (request.Name.Length == 0) return BadRequest("Company Name is required.");

		var clash = DuplicateError(request.Name, request.ShortName, 0);
		if (clash != null) return Conflict(clash);

		var item = _mapper.Map<Company>(request);
		// if (request.Logo is not null)
		// {
		// 	var url = await _service.UploadFile(request.Logo.OpenReadStream());
		// 	item.Logo = url;
		// }
		item.LocalCompanyName = item.Name;   // Company Details shows this name; keep both screens on one name
		item.CreatedAt = DateTime.UtcNow;
		// item.CreatedBy = GetClaim()!.Id;
		_repository.Add(item);
		_repository.Commit();
		return NoContent();
	}

	[HttpPut("{id:int}")]
	public async Task<IActionResult> Update(int id, [FromForm] CompanyUpdateRequest request)
	{
		var item = _repository.GetSingle(e => e.Id == id);
		if (item == null)
		{
			return NotFound($"Item not found: {id}");
		}

		request.Name = (request.Name ?? "").Trim();
		request.ShortName = string.IsNullOrWhiteSpace(request.ShortName) ? null : request.ShortName.Trim();
		if (request.Name.Length == 0) return BadRequest("Company Name is required.");

		var clash = DuplicateError(request.Name, request.ShortName, id);
		if (clash != null) return Conflict(clash);

		_mapper.Map(request, item);
		// if (request.Logo != null)
		// {
		// 	var stream = request.Logo.OpenReadStream();
		// 	// var url = await _service.ReplaceFile(item.Logo, stream);
		// 	item.Logo = url;
		// }
		item.LocalCompanyName = item.Name;   // renaming here must not leave Company Details on the old name
		item.UpdatedAt = DateTime.UtcNow;
		// item.UpdatedBy = GetClaim()!.Id;
		_repository.Update(item);
		_repository.Commit();
		return NoContent();
	}

	[HttpDelete]
	public IActionResult Delete(int id)
	{
		var item = _repository.GetSingle(e => e.Id == id);
		if (item == null)
		{
			return NotFound($"Item not found: {id}");
		}
		var transaction = TransactionCheck.FirstTransaction(_db);
		if (transaction != null)
		{
			return Conflict($"Cannot delete '{item.Name}': the system already has transactions ({transaction}).");
		}
		_repository.Remove(item);
		_repository.Commit();
		return NoContent();
	}
}