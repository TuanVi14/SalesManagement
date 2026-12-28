using SalesManagement.Desktop.Forms.Payments;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Desktop.Forms.Dashboard;

public sealed partial class MainForm
{
    private TabControl CreatePayments(SessionManager session)
    {
        var tabs = new TabControl { Name = "PaymentTabs", Dock = DockStyle.Fill };
        var canReadCash = _permissions.Contains("CashReport");
        if (_paymentPurposes.Length > 0)
        {
            var list = new TabPage("Phiếu thu chi") { Name = "PaymentListTab" };
            list.Controls.Add(new PaymentPage(session, _paymentPurposes, _paymentRecovery, canReadCash, ExpireBatchSessionAsync));
            tabs.TabPages.Add(list);
        }
        if (canReadCash)
        {
            var ledger = new TabPage("Sổ quỹ") { Name = "CashLedgerTab" };
            ledger.Controls.Add(new PaymentLedgerPage(session, null, _permissions, ExpireBatchSessionAsync));
            tabs.TabPages.Add(ledger);
        }
        return tabs;
    }

    private TabControl CreateDebtLedgers(SessionManager session)
    {
        var tabs = new TabControl { Name = "DebtLedgerTabs", Dock = DockStyle.Fill };
        var receivable = new TabPage("Phải thu") { Name = "ReceivableLedgerTab" };
        receivable.Controls.Add(new PaymentLedgerPage(session, 1, _permissions, ExpireBatchSessionAsync));
        var payable = new TabPage("Phải trả") { Name = "PayableLedgerTab" };
        payable.Controls.Add(new PaymentLedgerPage(session, 2, _permissions, ExpireBatchSessionAsync));
        tabs.TabPages.AddRange([receivable, payable]);
        return tabs;
    }
}
