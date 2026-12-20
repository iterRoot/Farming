namespace KamnttraApi.Modules.Company;

// Documents and journal entries carry no company id — every company shares the one
// set of books — so once any transaction exists no company may be deleted.
// Master data and setup (items, partners, accounts, warehouses) does not count.
public static class TransactionCheck
{
    private static readonly (string Label, Func<MyDbContext, bool> Exists)[] Transactions =
    {
        // SaleAR
        ("sales quotation", db => db.Set<KamnttraApi.Modules.SaleAR.SaleQuotion.SaleQuotion>().Any()),
        ("sales order", db => db.Set<KamnttraApi.Modules.SaleAR.SaleOrder.SaleOrder>().Any()),
        ("sales blanket agreement", db => db.Set<KamnttraApi.Modules.SaleAR.SaleBlanketAgreement.SaleBlanketAgreement>().Any()),
        ("delivery", db => db.Set<KamnttraApi.Modules.SaleAR.Delivery.Delivery>().Any()),
        ("return request", db => db.Set<KamnttraApi.Modules.SaleAR.ReturnRequest.ReturnRequest>().Any()),
        ("return", db => db.Set<KamnttraApi.Modules.SaleAR.Return.Return>().Any()),
        ("A/R down payment request", db => db.Set<KamnttraApi.Modules.SaleAR.ArDownPaymentRequest.ArDownPaymentRequest>().Any()),
        ("A/R down payment invoice", db => db.Set<KamnttraApi.Modules.SaleAR.ARDownPaymentInvoice.ARDownPaymentInvoice>().Any()),
        ("A/R invoice", db => db.Set<KamnttraApi.Modules.SaleAR.ARInvoice.ARInvoice>().Any()),
        ("A/R reserve invoice", db => db.Set<KamnttraApi.Modules.SaleAR.ARReserveInvoice.ARReserveInvoice>().Any()),
        ("A/R credit memo", db => db.Set<KamnttraApi.Modules.SaleAR.ARCreditNote.ARCreditNote>().Any()),
        // PurchaseAP
        ("purchase request", db => db.Set<KamnttraApi.Modules.PurchaseAP.PurchaseRequest.PurchaseRequest>().Any()),
        ("purchase quotation", db => db.Set<KamnttraApi.Modules.PurchaseAP.PurchaseQuotation.PurchaseQuotation>().Any()),
        ("purchase order", db => db.Set<KamnttraApi.Modules.PurchaseAP.PurchaseOrder.PurchaseOrder>().Any()),
        ("purchase blanket agreement", db => db.Set<KamnttraApi.Modules.PurchaseAP.PurchaseBlanketAgreement.PurchaseBlanketAgreement>().Any()),
        ("goods receipt PO", db => db.Set<KamnttraApi.Modules.PurchaseAP.GoodsReceiptPO.GoodsReceiptPO>().Any()),
        ("goods return request", db => db.Set<KamnttraApi.Modules.PurchaseAP.GoodsReturnRequest.GoodsReturnRequest>().Any()),
        ("goods return", db => db.Set<KamnttraApi.Modules.PurchaseAP.GoodsReturn.GoodsReturn>().Any()),
        ("A/P down payment request", db => db.Set<KamnttraApi.Modules.PurchaseAP.APDownPaymentRequest.APDownPaymentRequest>().Any()),
        ("A/P down payment invoice", db => db.Set<KamnttraApi.Modules.PurchaseAP.APDownPaymentInvoice.APDownPaymentInvoice>().Any()),
        ("A/P invoice", db => db.Set<KamnttraApi.Modules.PurchaseAP.APInvoice.APInvoice>().Any()),
        ("A/P reserve invoice", db => db.Set<KamnttraApi.Modules.PurchaseAP.APReserveInvoice.APReserveInvoice>().Any()),
        ("A/P credit memo", db => db.Set<KamnttraApi.Modules.PurchaseAP.APCreditNote.APCreditNote>().Any()),
        ("landed cost", db => db.Set<KamnttraApi.Modules.PurchaseAP.LandingCost.LandedCost>().Any()),
        // Inventory
        ("goods receipt", db => db.Set<KamnttraApi.Modules.Inventory.GoodsReceipt.GoodsReceipt>().Any()),
        ("goods issue", db => db.Set<KamnttraApi.Modules.Inventory.GoodsIssue.GoodsIssue>().Any()),
        ("stock transfer request", db => db.Set<KamnttraApi.Modules.Inventory.StockTransferRequest.StockTransferRequest>().Any()),
        ("stock transfer", db => db.Set<KamnttraApi.Modules.Inventory.StockTransfer.StockTransfer>().Any()),
        // InventoryManagement
        ("stock revaluation", db => db.Set<KamnttraApi.Modules.InventoryManagement.StockRevaluation.StockRevaluation>().Any()),
        ("inventory movement", db => db.Set<KamnttraApi.Modules.InventoryManagement.InventoryJournal.InventoryJournal>().Any()),
        ("production order", db => db.Set<KamnttraApi.Modules.InventoryManagement.ProductionOrder.ProductionOrder>().Any()),
        ("issue for production", db => db.Set<KamnttraApi.Modules.InventoryManagement.IssueForProduction.IssueForProduction>().Any()),
        ("receipt from production", db => db.Set<KamnttraApi.Modules.InventoryManagement.ReceiptFromProduction.ReceiptFromProduction>().Any()),
        // Banking
        ("incoming payment", db => db.Set<KamnttraApi.Modules.Banking.IncomingPayment.IncomingPayment>().Any()),
        ("outgoing payment", db => db.Set<KamnttraApi.Modules.Banking.OutgoingPayment.OutgoingPayment>().Any()),
        ("deposit", db => db.Set<KamnttraApi.Modules.Banking.Deposit.Deposit>().Any()),
        // Financials
        ("journal voucher", db => db.Set<KamnttraApi.Modules.Financials.JournalVoucher.JournalVoucher>().Any()),
        ("journal entry", db => db.Set<KamnttraApi.Modules.Financials.JournalEntry.JournalEntry>().Any()),
    };

    // The first kind of transaction found, or null when there are none.
    // Drafts, closed and void documents count too.
    public static string? FirstTransaction(MyDbContext db) =>
        Transactions.FirstOrDefault(t => t.Exists(db)).Label;
}
