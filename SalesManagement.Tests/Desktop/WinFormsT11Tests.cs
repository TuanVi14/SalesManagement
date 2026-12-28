using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Payments;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Forms.Payments;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    private static readonly DateOnly PaymentUiDate = new(2026, 12, 26);
    private static readonly byte[] PaymentUiVersion = [0, 0, 0, 0, 0, 0, 0, 1];
    private static readonly byte[] PaymentUiNextVersion = [0, 0, 0, 0, 0, 0, 0, 2];

    [Theory]
    [InlineData(1, 100000)]
    [InlineData(1, 120000)]
    [InlineData(2, 100000)]
    [InlineData(2, 120000)]
    [InlineData(3, 100000)]
    [InlineData(4, 100000)]
    public Task T11EditorSavesAndPostsEachPurpose(short purpose, int amount) => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(purpose);
        using var transport = PaymentTestTransport(fixture);
        var confirms = new List<string>();
        using var editor = PaymentTestEditor(transport, fixture, new(), null, text =>
        {
            confirms.Add(text);
            return confirms.Count == 2;
        });
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var cash = Find<ComboBox>(editor, "PaymentCash");
            var partner = Find<ComboBox>(editor, "PaymentPartner");
            var save = Find<Button>(editor, "PaymentSave");
            var post = Find<Button>(editor, "PaymentPost");
            var grid = Find<DataGridView>(editor, "PaymentDebts");
            switch (stage)
            {
                case 0 when cash.Enabled && cash.Items.Count > 0:
                    SelectPaymentCombo(Find<ComboBox>(editor, "PaymentPurpose"), purpose);
                    stage++;
                    break;
                case 1 when cash.Enabled && (purpose > 2 || partner.Enabled && partner.Items.Count > 0):
                    SelectPaymentCombo(cash, 5L);
                    SetSaleListDate(Find<DateTimePicker>(editor, "PaymentDate"), PaymentUiDate);
                    Find<TextBox>(editor, "PaymentAmount").Text = amount.ToString(CultureInfo.InvariantCulture);
                    if (purpose <= 2)
                    {
                        SelectPaymentCombo(partner, 2L);
                        stage++;
                    }
                    else
                    {
                        Assert.Empty(fixture.Drafts);
                        save.PerformClick();
                        Assert.Empty(fixture.Drafts);
                        Find<TextBox>(editor, "PaymentNote").Text = "Diễn giải thu chi kiểm thử";
                        stage = 4;
                    }
                    break;
                case 2 when Find<Button>(editor, "PaymentLoadDebts").Enabled:
                    Find<Button>(editor, "PaymentLoadDebts").PerformClick();
                    stage++;
                    break;
                case 3 when grid.Rows.Count >= 2 && Find<Button>(editor, "PaymentFifo").Enabled:
                    Assert.Contains("70.000", SaleGridText(grid));
                    Assert.Contains("50.000", SaleGridText(grid));
                    save.PerformClick();
                    Assert.Empty(fixture.Drafts);
                    Find<Button>(editor, "PaymentFifo").PerformClick();
                    stage++;
                    break;
                case 4 when save.Enabled && (purpose > 2 || fixture.FifoQueries.Count == 1 &&
                    SaleGridText(grid).Contains(amount == 120000 ? "50.000" : "30.000", StringComparison.Ordinal)):
                    if (purpose <= 2)
                    {
                        var fifo = Assert.Single(fixture.FifoQueries);
                        Assert.Contains("partnerId=2", fifo);
                        Assert.Contains($"direction={purpose}", fifo);
                        Assert.Contains($"amount={amount}", fifo);
                        Assert.Contains("businessDate=2026-12-26", fifo);
                        Assert.Contains(fixture.OpenDebtQueries, query => query.Contains($"direction={purpose}", StringComparison.Ordinal));
                        if (amount == 100000)
                        {
                            SetPaymentAllocation(grid, 0, "55000");
                            SetPaymentAllocation(grid, 1, "45000");
                        }
                    }
                    stage++;
                    Assert.True(InvokePaymentKey(editor, Keys.Control | Keys.S));
                    break;
                case 5 when fixture.Drafts.Count == 1 && post.Enabled:
                    var (verb, request) = Assert.Single(fixture.Drafts);
                    Assert.Equal(HttpMethod.Post, verb);
                    Assert.Equal(purpose, request.Purpose);
                    Assert.Equal(5, request.CashAccountId);
                    Assert.Equal(PaymentUiDate, request.BusinessDate);
                    Assert.Equal((decimal)amount, request.Amount);
                    Assert.Null(request.ExpectedVersion);
                    Assert.False(Find<ComboBox>(editor, "PaymentPurpose").Enabled);
                    if (purpose <= 2)
                    {
                        Assert.Equal(2L, request.PartnerId);
                        Assert.Collection(request.Allocations!,
                            row => Assert.Equal(new PaymentAllocationRequest(41, amount == 120000 ? 70000 : 55000), row),
                            row => Assert.Equal(new PaymentAllocationRequest(42, amount == 120000 ? 50000 : 45000), row));
                    }
                    else
                    {
                        Assert.Equal("Diễn giải thu chi kiểm thử", request.Note);
                        Assert.Empty(request.Allocations ?? []);
                    }
                    stage++;
                    Assert.True(InvokePaymentKey(editor, Keys.Control | Keys.Enter));
                    break;
                case 6 when confirms.Count == 1 && post.Enabled:
                    Assert.Empty(fixture.Posts);
                    Assert.Contains("Quỹ tiền mặt thử nghiệm", confirms[0]);
                    Assert.Contains(amount == 120000 ? "120.000" : "100.000", confirms[0]);
                    if (purpose <= 2)
                    {
                        Assert.Contains(fixture.PartnerName, confirms[0]);
                        Assert.Contains("phân bổ", confirms[0], StringComparison.OrdinalIgnoreCase);
                    }
                    stage++;
                    post.PerformClick();
                    break;
                case 7 when fixture.Posted && !post.Enabled && !save.Enabled:
                    var attempt = Assert.Single(fixture.Posts);
                    Assert.True(Guid.TryParseExact(attempt.Key, "D", out _));
                    Assert.Equal(PaymentUiVersion, attempt.Input.ExpectedVersion);
                    Assert.Contains(fixture.Number, Find<Label>(editor, "PaymentNumber").Text);
                    Assert.True(Find<TextBox>(editor, "PaymentAmount").ReadOnly || !Find<TextBox>(editor, "PaymentAmount").Enabled);
                    Assert.True(grid.ReadOnly || !grid.Visible);
                    Capture(editor, $"t11-payment-{purpose}-{amount}");
                    return true;
            }
            return false;
        });
    });

    [Fact]
    public Task T11ReopenedDraftSavesWithExpectedVersionAndKeepsActionsReachable() => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(3);
        using var transport = PaymentTestTransport(fixture);
        using var editor = PaymentTestEditor(transport, fixture, new(), fixture.Response(), _ => throw new InvalidOperationException());
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var note = Find<TextBox>(editor, "PaymentNote");
            var save = Find<Button>(editor, "PaymentSave");
            if (stage == 0 && note.Enabled && Find<ComboBox>(editor, "PaymentCash").Items.Count > 0)
            {
                Assert.Equal("Diễn giải ban đầu", note.Text);
                Assert.False(Find<ComboBox>(editor, "PaymentPurpose").Enabled);
                stage++;
                note.Text = "Diễn giải đã chỉnh sửa đủ dài để kiểm tra nội dung khi cửa sổ thu nhỏ";
                Assert.True(InvokePaymentKey(editor, Keys.Control | Keys.S));
            }
            if (stage != 1 || fixture.Drafts.Count != 1 || !Find<Button>(editor, "PaymentPost").Enabled) return false;
            var (verb, request) = Assert.Single(fixture.Drafts);
            Assert.Equal(HttpMethod.Patch, verb);
            Assert.Equal(PaymentUiVersion, request.ExpectedVersion);
            Assert.Equal(note.Text, request.Note);
            Assert.Empty(fixture.Posts);
            editor.WindowState = FormWindowState.Normal;
            editor.Size = editor.MinimumSize;
            AssertSaleActionOnScreen(editor, "PaymentSave");
            AssertSaleActionOnScreen(editor, "PaymentPost");
            AssertSaleActionOnScreen(editor, "PaymentClose");
            Assert.True(note.CanSelect);
            Assert.False(save.Enabled);
            note.AppendText(" · Sửa thêm ở kích thước tối thiểu");
            Assert.True(save.CanSelect);
            var toolTip = Assert.IsType<ToolTip>(typeof(PaymentEditor).GetField("_tip", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(editor));
            var cash = Find<ComboBox>(editor, "PaymentCash");
            Assert.Equal(cash.Text, toolTip.GetToolTip(cash));
            Assert.Contains("Quỹ tiền mặt thử nghiệm", cash.Text);
            Assert.Equal(note.Text, toolTip.GetToolTip(note));
            return true;
        });
    });

    [Fact]
    public Task T11ChangedDebtBeforePostKeepsAllocationsForReview() => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(1);
        using var transport = PaymentTestTransport(fixture);
        var confirmations = new List<string>();
        using var editor = PaymentTestEditor(transport, fixture, new(), fixture.Response(), text =>
        {
            confirmations.Add(text);
            return false;
        });
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var post = Find<Button>(editor, "PaymentPost");
            var grid = Find<DataGridView>(editor, "PaymentDebts");
            if (!post.Enabled || grid.Rows.Count != 2) return false;
            if (stage == 0)
            {
                Assert.Contains("70.000", SaleGridText(grid));
                fixture.FirstOutstanding = 65_000m;
                stage++;
                post.PerformClick();
                return false;
            }
            if (stage == 1)
            {
                var notice = Find<Label>(editor, "PaymentNotice").Text;
                Assert.Contains("thay đổi", notice, StringComparison.OrdinalIgnoreCase);
                Assert.Empty(confirmations);
                Assert.Empty(fixture.Posts);
                Assert.Equal("65.000", grid.Rows[0].Cells["PaymentOutstanding"].Value);
                Assert.Equal("55.000", grid.Rows[0].Cells["PaymentAllocated"].Value);
                Assert.Equal("45.000", grid.Rows[1].Cells["PaymentAllocated"].Value);
                stage++;
                post.PerformClick();
                return false;
            }
            Assert.Contains("100.000", Assert.Single(confirmations));
            Assert.Empty(fixture.Posts);
            Assert.Empty(fixture.Drafts);
            return true;
        });
    });

    [Theory]
    [InlineData("committed")]
    [InlineData("draft")]
    [InlineData("changed")]
    public Task T11LostPostRequiresLookupAndRetriesOnlyUnchangedDraft(string outcome) => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(3) { LostPostOutcome = outcome };
        using var transport = PaymentTestTransport(fixture);
        var confirmations = new List<string>();
        using var editor = PaymentTestEditor(transport, fixture, new(), fixture.Response(), text =>
        {
            confirmations.Add(text);
            return true;
        });
        var stage = 0;
        var readsBeforeLookup = 0;
        RunWithObservation(editor, () =>
        {
            var post = Find<Button>(editor, "PaymentPost");
            var reload = Find<Button>(editor, "PaymentReload");
            var retry = Find<Button>(editor, "PaymentRetry");
            if (stage == 0 && post.Enabled)
            {
                stage++;
                post.PerformClick();
            }
            if (stage == 1 && fixture.Posts.Count == 1 && !post.Enabled && reload.Enabled)
            {
                Assert.False(Find<Button>(editor, "PaymentSave").Enabled);
                Assert.False(retry.Enabled && retry.Visible);
                Assert.Contains("chưa", Find<Label>(editor, "PaymentNotice").Text, StringComparison.OrdinalIgnoreCase);
                readsBeforeLookup = fixture.DetailReads;
                stage++;
                reload.PerformClick();
            }
            if (stage == 2 && outcome == "draft" && fixture.DetailReads > readsBeforeLookup && retry.Enabled && retry.Visible)
            {
                Assert.False(post.Enabled);
                stage++;
                retry.PerformClick();
            }
            if (stage < 2 || fixture.DetailReads <= readsBeforeLookup || !reload.Enabled) return false;
            if (outcome == "changed")
            {
                Assert.False(retry.Enabled && retry.Visible);
                Assert.Single(fixture.Posts);
                Assert.Single(confirmations);
                Assert.False(fixture.Posted);
                return true;
            }
            if (!fixture.Posted || post.Enabled || (outcome == "draft" && stage != 3)) return false;
            Assert.Equal(outcome == "draft" ? 2 : 1, fixture.Posts.Count);
            Assert.All(fixture.Posts, attempt =>
            {
                Assert.Equal(fixture.Posts[0].Key, attempt.Key);
                Assert.Equal(fixture.Posts[0].RawBody, attempt.RawBody);
            });
            Assert.Equal(outcome == "draft" ? 2 : 1, confirmations.Count);
            Assert.All(confirmations, text =>
            {
                Assert.Contains("Quỹ tiền mặt thử nghiệm", text);
                Assert.Contains("100.000", text);
            });
            Assert.Empty(fixture.Drafts);
            return true;
        });
    });

    [Theory]
    [InlineData(409, "payment_cash_insufficient", "cashAccountId")]
    [InlineData(409, "payment_allocation_exceeds_outstanding", "allocations")]
    [InlineData(409, "stale_row_version", "expectedVersion")]
    [InlineData(403, "payment_purpose_forbidden", "purpose")]
    [InlineData(422, "invalid_payment_amount", "amount")]
    public Task T11PostErrorKeepsDraftAndShowsProblem(int status, string code, string field) => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(3) { PostFailure = (status, code, field) };
        using var transport = PaymentTestTransport(fixture);
        using var editor = PaymentTestEditor(transport, fixture, new(), fixture.Response(), _ => true);
        var started = false;
        RunWithObservation(editor, () =>
        {
            var post = Find<Button>(editor, "PaymentPost");
            if (!started && post.Enabled)
            {
                started = true;
                post.PerformClick();
            }
            if (!started || fixture.Posts.Count != 1 || !Find<Button>(editor, "PaymentReload").Enabled) return false;
            var notice = Find<Label>(editor, "PaymentNotice").Text;
            Assert.False(string.IsNullOrWhiteSpace(notice));
            Assert.False(fixture.Posted);
            Assert.False(Find<Button>(editor, "PaymentRetry") is { Enabled: true, Visible: true });
            return true;
        });
    });

    [Fact]
    public Task T11LostCreateIsNotReplayed() => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(3) { LoseDraftReply = true };
        using var transport = PaymentTestTransport(fixture);
        using var editor = PaymentTestEditor(transport, fixture, new(), null, _ => throw new InvalidOperationException());
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var save = Find<Button>(editor, "PaymentSave");
            var cash = Find<ComboBox>(editor, "PaymentCash");
            if (stage == 0 && cash.Enabled && cash.Items.Count > 0)
            {
                SelectPaymentCombo(Find<ComboBox>(editor, "PaymentPurpose"), (short)3);
                stage++;
            }
            if (stage == 1 && cash.Enabled && cash.Items.Count > 0)
            {
                SelectPaymentCombo(cash, 5L);
                Find<TextBox>(editor, "PaymentAmount").Text = "100000";
                Find<TextBox>(editor, "PaymentNote").Text = "Lưu nháp chưa rõ kết quả";
                stage++;
                save.PerformClick();
            }
            if (stage != 2 || fixture.Drafts.Count != 1 || string.IsNullOrWhiteSpace(Find<Label>(editor, "PaymentNotice").Text))
                return false;
            Assert.False(save.Enabled);
            Assert.False(Find<Button>(editor, "PaymentPost").Enabled);
            InvokePaymentKey(editor, Keys.Control | Keys.S);
            Assert.Single(fixture.Drafts);
            Assert.Empty(fixture.Posts);
            return true;
        });
    });

    [Fact]
    public Task T11PostUnauthorizedEndsEditorSessionWithoutReplay() => RunStaAsync(() =>
    {
        var fixture = new PaymentUiFixture(3) { PostFailure = (401, "invalid_session", "expectedVersion") };
        using var transport = PaymentTestTransport(fixture);
        using var editor = PaymentTestEditor(transport, fixture, new(), fixture.Response(), _ => true);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var started = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 75 };
        timer.Tick += (_, _) =>
        {
            if (elapsed.Elapsed > TimeSpan.FromSeconds(15))
            {
                Application.ExitThread();
                return;
            }
            var post = Find<Button>(editor, "PaymentPost");
            if (started || !post.Enabled) return;
            started = true;
            post.PerformClick();
        };
        timer.Start();
        Application.Run(editor);
        Assert.IsAssignableFrom<SessionExpiredException>(editor.Expired);
        Assert.Single(fixture.Posts);
        Assert.False(fixture.Posted);
    });

    [Theory]
    [InlineData("Admin", true, true, true)]
    [InlineData("Cashier", true, false, false)]
    [InlineData("Warehouse", false, false, false)]
    [InlineData("CashReporter", false, false, true)]
    [InlineData("DebtReader", false, true, false)]
    public Task T11NavigationUsesPaymentAndLedgerPermissions(string role, bool payments, bool debt, bool cash) => RunStaAsync(() =>
    {
        string[] permissions = role switch
        {
            "Admin" => ["CatalogRead", "CashReceiptPost", "CashExpensePost", "DebtReadAll", "CashReport"],
            "Cashier" => ["CatalogRead", "CashReceiptPost", "SalePost"],
            "Warehouse" => ["CatalogRead", "PurchasePost", "PurchaseReturnPost"],
            "CashReporter" => ["CatalogRead", "CashReport"],
            _ => ["CatalogRead", "DebtReadAll"]
        };
        var profile = Profile with { RoleCodes = [role], PermissionCodes = permissions };
        var fixture = new PaymentUiFixture(1) { UserProfile = profile };
        using var transport = PaymentTestTransport(fixture);
        using var form = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile, 200);
        var openedCash = false;
        RunWithObservation(form, () =>
        {
            if (ConnectionText(form) != "Đã kết nối") return false;
            Assert.Equal(debt, form.Controls.Find("DebtNavigation", true).Length == 1);
            Assert.Equal(payments || cash, form.Controls.Find("CashNavigation", true).Length == 1);
            if (!payments && !cash)
            {
                Assert.Empty(fixture.ListQueries);
                Assert.Empty(fixture.ReportQueries);
                return true;
            }
            if (!openedCash)
            {
                openedCash = true;
                Find<Button>(form, "CashNavigation").PerformClick();
            }
            if (form.Controls.Find("PaymentTabs", true).SingleOrDefault() is not TabControl tabs) return false;
            Assert.Equal(payments, tabs.TabPages.ContainsKey("PaymentListTab"));
            Assert.Equal(cash, tabs.TabPages.ContainsKey("CashLedgerTab"));
            if (role == "Cashier")
            {
                var filter = Find<ComboBox>(form, "PaymentPurposeFilter");
                var captions = filter.Items.Cast<object>().Select(item => filter.GetItemText(item) ?? "");
                Assert.Contains(captions, caption => caption.Contains("phải thu", StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(captions, caption => caption.Contains("phải trả", StringComparison.OrdinalIgnoreCase) ||
                    caption.Contains("khác", StringComparison.OrdinalIgnoreCase));
                Assert.Empty(fixture.ReportQueries);
            }
            if (!payments) Assert.Empty(fixture.ListQueries);
            return true;
        });
    });

    [Fact]
    public Task T11PaymentListFiltersPagesAndRecoversTimedOutReadOnlyLookup() => RunStaAsync(() =>
    {
        var profile = PaymentAdminProfile();
        var fixture = new PaymentUiFixture(3) { UserProfile = profile, Posted = true, TimeoutFirstDetail = true };
        using var transport = PaymentTestTransport(fixture, TimeSpan.FromMilliseconds(350));
        using var form = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile, 500);
        var stage = 0;
        var beforeFilter = 0;
        RunWithObservation(form, () =>
        {
            if (ConnectionText(form) != "Đã kết nối") return false;
            if (stage == 0)
            {
                stage++;
                Find<Button>(form, "CashNavigation").PerformClick();
            }
            if (form.Controls.Find("PaymentList", true).SingleOrDefault() is not DataGridView grid || grid.Rows.Count == 0)
                return false;
            var find = Find<Button>(form, "PaymentFind");
            var open = Find<Button>(form, "PaymentOpen");
            if (stage == 1 && find.Enabled)
            {
                Assert.Contains(fixture.Number, SaleGridText(grid));
                Find<TextBox>(form, "PaymentSearch").Text = fixture.Number;
                SelectPaymentText(Find<ComboBox>(form, "PaymentStatus"), "ghi sổ");
                SelectPaymentText(Find<ComboBox>(form, "PaymentPurposeFilter"), "thu khác");
                beforeFilter = fixture.ListQueries.Count;
                stage++;
                find.PerformClick();
            }
            if (stage == 2 && fixture.ListQueries.Count > beforeFilter && find.Enabled)
            {
                Assert.Contains("purpose=3", fixture.ListQueries[^1]);
                Assert.Contains("status=1", fixture.ListQueries[^1]);
                Assert.Contains($"search={fixture.Number}", fixture.ListQueries[^1]);
                stage++;
                Find<Button>(form, "PaymentNext").PerformClick();
            }
            if (stage == 3 && fixture.ListQueries[^1].Contains("page=2", StringComparison.Ordinal) && open.Enabled)
            {
                Assert.Contains($"search={fixture.Number}", fixture.ListQueries[^1]);
                grid.CurrentCell = grid.Rows[0].Cells.Cast<DataGridViewCell>().First(cell => cell.Visible);
                stage++;
                open.PerformClick();
            }
            var editor = Application.OpenForms.OfType<PaymentEditor>().SingleOrDefault();
            if (stage == 4 && fixture.DetailReads == 1 && open.Enabled && editor is null)
            {
                Assert.Empty(fixture.Posts);
                stage++;
                open.PerformClick();
            }
            if (stage < 4 || editor is null)
                return false;
            Assert.Equal(2, fixture.DetailReads);
            Assert.Contains(fixture.Number, Find<Label>(editor, "PaymentNumber").Text);
            Assert.False(Find<Button>(editor, "PaymentSave").Enabled);
            Assert.False(Find<Button>(editor, "PaymentPost").Enabled);
            Assert.Empty(fixture.Drafts);
            Assert.Empty(fixture.Posts);
            editor.Close();
            return true;
        });
    });

    [Fact]
    public Task T11CashLedgerShowsFilteredTotalsAndDocumentReferencesWithoutWriting() => RunStaAsync(() =>
    {
        var profile = PaymentAdminProfile();
        var fixture = new PaymentUiFixture(3) { UserProfile = profile, Posted = true };
        using var transport = PaymentTestTransport(fixture);
        using var form = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile, 500);
        var stage = 0;
        RunWithObservation(form, () =>
        {
            if (ConnectionText(form) != "Đã kết nối") return false;
            if (stage == 0)
            {
                stage++;
                Find<Button>(form, "CashNavigation").PerformClick();
            }
            if (form.Controls.Find("PaymentTabs", true).SingleOrDefault() is not TabControl tabs) return false;
            if (stage == 1)
            {
                stage++;
                tabs.SelectedTab = tabs.TabPages["CashLedgerTab"];
            }
            var cashTab = tabs.SelectedTab!;
            if (cashTab.Controls.Find("LedgerGrid", true).SingleOrDefault() is not DataGridView grid) return false;
            var find = PaymentWithin<Button>(cashTab, "LedgerFind");
            if (stage == 2 && grid.Rows.Count == 2 && find.Enabled)
            {
                Assert.Contains("275.000", PaymentWithin<Label>(cashTab, "LedgerTotals").Text);
                Assert.Contains("số dư", PaymentWithin<Label>(cashTab, "LedgerScope").Text, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Diễn giải phiếu độc lập", SaleGridText(grid));
                Assert.Contains("Chi từ hóa đơn", SaleGridText(grid));
                grid.CurrentCell = grid.Rows[1].Cells.Cast<DataGridViewCell>().First(cell => cell.Visible);
                PaymentWithin<Button>(cashTab, "LedgerSource").PerformClick();
                Assert.Contains("55", PaymentWithin<Control>(cashTab, "LedgerReference").Text);
                PaymentWithin<NumericUpDown>(cashTab, "LedgerAccountId").Value = 5;
                PaymentWithin<NumericUpDown>(cashTab, "LedgerPartnerId").Value = 2;
                PaymentWithin<ComboBox>(cashTab, "LedgerPurpose").SelectedIndex = 3;
                PaymentWithin<TextBox>(cashTab, "LedgerSearch").Text = "Phiếu QA";
                SetSaleListDate(PaymentWithin<DateTimePicker>(cashTab, "LedgerFrom"), PaymentUiDate.AddDays(-1));
                SetSaleListDate(PaymentWithin<DateTimePicker>(cashTab, "LedgerTo"), PaymentUiDate);
                stage++;
                find.PerformClick();
            }
            if (stage == 3 && PaymentWithin<Label>(cashTab, "LedgerScope").Text.Contains("phạm vi lọc", StringComparison.OrdinalIgnoreCase) && find.Enabled)
            {
                Assert.Contains("95.000", PaymentWithin<Label>(cashTab, "LedgerTotals").Text);
                Assert.DoesNotContain("Chi từ hóa đơn", SaleGridText(grid));
                var report = fixture.ReportQueries[^1];
                Assert.Equal("/api/v1/reports/cash-ledger", report.Path);
                Assert.Contains("fromDate=2026-12-25", report.Query);
                Assert.Contains("toDate=2026-12-26", report.Query);
                Assert.Contains("cashAccountId=5", report.Query);
                Assert.Contains("partnerId=2", report.Query);
                Assert.Contains("purpose=3", report.Query);
                Assert.Contains("search=Phiếu QA", report.Query);
                stage++;
                PaymentWithin<Button>(cashTab, "LedgerNext").PerformClick();
            }
            if (stage != 4 || fixture.ReportQueries.Count < 3 ||
                !fixture.ReportQueries[^1].Query.Contains("page=2", StringComparison.Ordinal) || !find.Enabled) return false;
            Assert.Contains("purpose=3", fixture.ReportQueries[^1].Query);
            Assert.Empty(fixture.Drafts);
            Assert.Empty(fixture.Posts);
            return true;
        });
    });

    [Fact]
    public Task T11DebtLedgerKeepsReceivablesAndPayablesSeparate() => RunStaAsync(() =>
    {
        var profile = PaymentAdminProfile();
        var fixture = new PaymentUiFixture(1) { UserProfile = profile };
        using var transport = PaymentTestTransport(fixture);
        using var form = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile, 500);
        var stage = 0;
        RunWithObservation(form, () =>
        {
            if (ConnectionText(form) != "Đã kết nối") return false;
            if (stage == 0)
            {
                stage++;
                Find<Button>(form, "DebtNavigation").PerformClick();
            }
            if (form.Controls.Find("DebtLedgerTabs", true).SingleOrDefault() is not TabControl tabs) return false;
            var tab = tabs.SelectedTab!;
            if (tab.Controls.Find("LedgerGrid", true).SingleOrDefault() is not DataGridView grid) return false;
            var find = PaymentWithin<Button>(tab, "LedgerFind");
            if (stage == 1 && find.Enabled && grid.Rows.Count == 2)
            {
                Assert.Equal("ReceivableLedgerTab", tab.Name);
                Assert.Contains(fixture.ReportQueries, call => call.Path == "/api/v1/reports/debt-ledger" &&
                    call.Query.Contains("direction=1", StringComparison.Ordinal));
                Assert.Contains("275.000", PaymentWithin<Label>(tab, "LedgerTotals").Text);
                stage++;
                tabs.SelectedTab = tabs.TabPages["PayableLedgerTab"];
                return false;
            }
            if (stage == 2 && find.Enabled && grid.Rows.Count == 2)
            {
                Assert.Equal("PayableLedgerTab", tab.Name);
                Assert.Contains(fixture.ReportQueries, call => call.Path == "/api/v1/reports/debt-ledger" &&
                    call.Query.Contains("direction=2", StringComparison.Ordinal));
                PaymentWithin<ComboBox>(tab, "LedgerView").SelectedIndex = 1;
                stage++;
                find.PerformClick();
                return false;
            }
            if (stage != 3 || !find.Enabled || !fixture.ReportQueries.Any(call => call.Path == "/api/v1/reports/debt-summary")) return false;
            Assert.Equal(1, grid.Rows.Count);
            Assert.Contains("275.000", SaleGridText(grid));
            Assert.Contains(fixture.ReportQueries, call => call.Path == "/api/v1/reports/debt-summary" &&
                call.Query.Contains("direction=2", StringComparison.Ordinal));
            Assert.Empty(fixture.Drafts);
            Assert.Empty(fixture.Posts);
            return true;
        });
    });

    private static SessionProfileResponse PaymentAdminProfile() => Profile with
    {
        RoleCodes = ["Admin"],
        PermissionCodes = ["CatalogRead", "CashReceiptPost", "CashExpensePost", "CashReport", "DebtReadAll"]
    };

    private static T PaymentWithin<T>(Control parent, string name) where T : Control =>
        Assert.IsAssignableFrom<T>(Assert.Single(parent.Controls.Find(name, searchAllChildren: true)));

    private static void SelectPaymentText(ComboBox combo, string text) =>
        combo.SelectedIndex = Enumerable.Range(0, combo.Items.Count)
            .Single(i => combo.GetItemText(combo.Items[i])?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);

    private static AuthenticationClient PaymentTestTransport(PaymentUiFixture fixture, TimeSpan? timeout = null) =>
        new(new TestHandler(fixture.SendAsync), timeout);

    private static PaymentEditor PaymentTestEditor(AuthenticationClient transport, PaymentUiFixture fixture,
        PaymentRecovery recovery, PaymentResponse? document, Func<string, bool> confirm)
    {
        var editor = new PaymentEditor(new SessionManager(transport, Endpoint, FreshTokens()), [1, 2, 3, 4],
            recovery, false, document, CancellationToken.None, confirm);
        editor.UpdateConnection(true);
        return editor;
    }

    private static void SelectPaymentCombo(ComboBox combo, object key)
    {
        combo.SelectedValue = key;
        Assert.Equal(key, combo.SelectedValue);
    }

    private static void SetPaymentAllocation(DataGridView grid, int row, string amount) =>
        grid.Rows[row].Cells["PaymentAllocated"].Value = amount;

    private static bool InvokePaymentKey(PaymentEditor editor, Keys key) =>
        (bool)typeof(PaymentEditor).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, [Message.Create(editor.Handle, 0, 0, 0), key])!;

    private sealed class PaymentUiFixture(short purpose)
    {
        public const string BasePath = "/api/v1/payments";
        public const string DetailPath = BasePath + "/31";
        public string PartnerName { get; } = "Công ty QA với tên đối tác dài phục vụ kiểm thử thu chi";
        public string Number => purpose is 1 or 3 ? "PT-2026-000003" : "PC-2026-000003";
        public bool Posted { get; set; }
        public string? LostPostOutcome { get; init; }
        public bool LoseDraftReply { get; init; }
        public bool TimeoutFirstDetail { get; init; }
        public decimal FirstOutstanding { get; set; } = 70_000m;
        public (int Status, string Code, string Field)? PostFailure { get; init; }
        public SessionProfileResponse UserProfile { get; set; } = Profile;
        public List<(HttpMethod Verb, PaymentDraftRequest Request)> Drafts { get; } = [];
        public List<(string Key, string RawBody, PostPaymentRequest Input)> Posts { get; } = [];
        public List<string> ListQueries { get; } = [];
        public List<string> OpenDebtQueries { get; } = [];
        public List<string> FifoQueries { get; } = [];
        public List<(string Path, string Query)> ReportQueries { get; } = [];
        public int DetailReads { get; private set; }
        private PaymentDraftRequest? _draft;

        public PaymentResponse Response()
        {
            var direction = purpose is 1 or 3 ? (short)1 : (short)2;
            return new(31, Posted ? Number : null, Posted ? (short)1 : (short)0, direction, purpose,
                _draft?.PartnerId ?? (purpose <= 2 ? 2L : null), 5, PaymentUiDate, _draft?.Amount ?? 100_000m,
                _draft?.Note ?? "Diễn giải ban đầu",
                Posted || Drafts.Count > 1 || (LostPostOutcome == "changed" && Posts.Count != 0)
                    ? PaymentUiNextVersion : PaymentUiVersion,
                _draft?.Allocations ?? (purpose <= 2 ? [new(41, 55_000m), new(42, 45_000m)] : []));
        }

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            var path = uri.AbsolutePath;
            var query = Uri.UnescapeDataString(uri.Query);
            if (path.StartsWith("/health/", StringComparison.Ordinal)) return new(HttpStatusCode.OK);
            if (path == "/api/v1/auth/me") return Json(UserProfile);
            if (path == "/api/v1/auth/refresh") return new(HttpStatusCode.Unauthorized);
            if (path == "/api/v1/auth/logout") return new(HttpStatusCode.NoContent);
            if (path is "/api/v1/partners" or "/api/v1/partners/2")
            {
                var partner = new PartnerResponse(2, "DOITAC", PartnerName, null, null, null, null, null, true, true, true, PaymentUiVersion);
                return path == "/api/v1/partners" ? SaleFixturePage(partner) : Json(partner);
            }
            if (path is "/api/v1/cash-accounts" or "/api/v1/cash-accounts/5")
            {
                var cash = new CatalogItem(5, "TM", "Quỹ tiền mặt thử nghiệm", true, PaymentUiVersion, Method: 1);
                return path == "/api/v1/cash-accounts" ? SaleFixturePage(cash) : Json(cash);
            }
            if (path == BasePath + "/open-debts")
            {
                OpenDebtQueries.Add(query);
                return SaleFixturePage<OpenDebtResponse>(
                    new(41, 2, purpose, PaymentUiDate.AddDays(-2), null, 51, null, FirstOutstanding),
                    new(42, 2, purpose, PaymentUiDate.AddDays(-1), null, 52, null, 50_000m));
            }
            if (path == BasePath + "/fifo")
            {
                FifoQueries.Add(query);
                var amount = query.Contains("amount=120000", StringComparison.Ordinal) ? 120_000m : 100_000m;
                return Json(new PaymentAllocationSuggestion(2, purpose, amount, 120_000m,
                    [new(41, 70_000m), new(42, amount - 70_000m)]));
            }
            if (path == BasePath && request.Method == HttpMethod.Get)
            {
                ListQueries.Add(query);
                var payment = Response();
                var page = query.Contains("page=2", StringComparison.Ordinal) ? 2 : 1;
                return Json(new PagedResult<PaymentSummary>([new(payment.Id, payment.Number, payment.Status,
                    payment.Direction, payment.Purpose, payment.PartnerId, payment.CashAccountId, payment.BusinessDate,
                    payment.Amount, payment.Note)], page, 50, 51));
            }
            if (path == DetailPath && request.Method == HttpMethod.Get)
            {
                DetailReads++;
                if (TimeoutFirstDetail && DetailReads == 1) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return Json(Response());
            }
            if ((path == BasePath && request.Method == HttpMethod.Post) || (path == DetailPath && request.Method == HttpMethod.Patch))
            {
                _draft = Assert.IsType<PaymentDraftRequest>(await request.Content!.ReadFromJsonAsync<PaymentDraftRequest>(cancellationToken: ct));
                Drafts.Add((request.Method, _draft));
                if (LoseDraftReply) throw new HttpRequestException("Fixture lost create response");
                var reply = Json(Response());
                if (request.Method == HttpMethod.Post) reply.StatusCode = HttpStatusCode.Created;
                return reply;
            }
            if (path == DetailPath + "/post" && request.Method == HttpMethod.Post)
            {
                var key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
                var body = await request.Content!.ReadAsStringAsync(ct);
                var input = Assert.IsType<PostPaymentRequest>(await request.Content.ReadFromJsonAsync<PostPaymentRequest>(cancellationToken: ct));
                Posts.Add((key, body, input));
                if (PostFailure is { } failure)
                    return SaleFixtureProblem((HttpStatusCode)failure.Status, failure.Code, failure.Field);
                if (LostPostOutcome is not null && Posts.Count == 1)
                {
                    Posted = LostPostOutcome == "committed";
                    throw new HttpRequestException("Fixture lost post response");
                }
                Posted = true;
                return Json(Response());
            }
            if (path.StartsWith("/api/v1/reports/", StringComparison.Ordinal))
            {
                ReportQueries.Add((path, query));
                return Report(path, query);
            }
            throw new InvalidOperationException("Unexpected fixture request " + request.Method + " " + path);
        }

        private HttpResponseMessage Report(string path, string query)
        {
            var page = query.Contains("page=2", StringComparison.Ordinal) ? 2 : 1;
            var direction = query.Contains("direction=2", StringComparison.Ordinal) ? (short)2 : (short)1;
            var filtered = query.Contains("purpose=", StringComparison.Ordinal) ||
                query.Contains("search=", StringComparison.Ordinal) || query.Contains("partnerId=", StringComparison.Ordinal);
            var totals = filtered ? new LedgerTotals(20_000m, 75_000m, 0m, 95_000m) :
                new LedgerTotals(100_000m, 250_000m, 75_000m, 275_000m);
            var independent = new CashLedgerLine(61, 5, 1, PaymentUiDate, 75_000m, 31, Number, 3, 2,
                filtered ? "Phiếu QA · Diễn giải phiếu độc lập" : "Diễn giải phiếu độc lập", null, null, null);
            var refund = new CashLedgerLine(62, 5, 1, PaymentUiDate, -75_000m, 32, "PC-2026-000007", 7, 2,
                "Chi từ hóa đơn", 55, null, null);
            CashLedgerLine[] cash = filtered ? [independent] : [independent, refund];
            return path switch
            {
                "/api/v1/reports/cash-ledger" => Json(new PeriodLedger<CashLedgerLine>(PaymentUiDate.AddDays(-1), PaymentUiDate, totals,
                    new PagedResult<CashLedgerLine>(cash, page, 50, 50 + cash.Length))),
                "/api/v1/reports/debt-summary" => Json(new PagedResult<DebtSummaryLine>(
                    [new(2, direction, totals)], page, 50, 51)),
                "/api/v1/reports/debt-ledger" => Json(new PeriodLedger<DebtLedgerLine>(PaymentUiDate.AddDays(-1), PaymentUiDate, totals,
                    new PagedResult<DebtLedgerLine>([
                        new(71, 41, 2, direction, PaymentUiDate, -75_000m, 2, null, 31, null, null),
                        new(72, 42, 2, direction, PaymentUiDate, 250_000m, 1, 55, null, null, null)], page, 50, 52))),
                _ => throw new InvalidOperationException("Unexpected report " + path)
            };
        }
    }
}
