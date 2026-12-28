using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Selling;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Forms.Selling;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    private static readonly DateOnly SaleTestDate = new(2026, 12, 23);
    private static readonly byte[] SaleTestVersion = [0, 0, 0, 0, 0, 0, 0, 1];
    private static readonly byte[] SaleTestNewVersion = [0, 0, 0, 0, 0, 0, 0, 2];
    private static readonly ProductResponse SaleTestProduct = new(3, "SP-T09", "Nước uống đóng chai dùng trong nghiệm thu",
        null, null, 6, 60_000, null, 0, true, SaleTestVersion, [new(6, 1, "123456789"), new(7, 10, "987654321")]);
    private static readonly PartnerResponse SaleTestCustomer = new(2, "KH-T09", "Khách thử nghiệm", null, "0900000009",
        "Địa chỉ thử nghiệm", null, null, true, false, true, SaleTestVersion);
    private static readonly SaleDocumentResponse SaleTestDraft = new(41, null, 0, SaleTestDate, 2, SaleTestCustomer.FullName,
        null, null, 240_000, 0, 240_000, 180_000, 60_000, 5, null, SaleTestVersion, DateTime.UnixEpoch, null,
        [new(1, 1, 3, "SP-T09", SaleTestProduct.Name, 4, 6, "Chai", 4, 1, 4, 60_000, false, 240_000, 0, 240_000)],
        SaleTestCustomer.Address);
    private static readonly SaleDocumentResponse SaleTestPosted = SaleTestDraft with
    {
        Number = "BH-2026-000001",
        Status = 1,
        RowVersion = SaleTestNewVersion,
        PostedAtUtc = DateTime.UnixEpoch.AddDays(1)
    };

    [Fact]
    public Task SalesListFiltersPagesAndOpensDocument() => RunStaAsync(() =>
    {
        var queries = new List<string>();
        var details = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/api/v1/documents")
            {
                queries.Add(Uri.UnescapeDataString(uri.Query));
                var secondPage = queries[^1].Contains("page=2&", StringComparison.Ordinal);
                return Task.FromResult(Json(new PagedResult<SaleDocumentResponse>(
                    secondPage ? [SaleTestDraft] : [SaleTestPosted], secondPage ? 2 : 1, 50, 51)));
            }
            if (uri.AbsolutePath == "/api/v1/documents/41")
            {
                details++;
                return Task.FromResult(Json(SaleTestDraft));
            }
            return Task.FromResult(SaleFixtureRead(request));
        }));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), Profile,
            pollIntervalMilliseconds: 150);
        var stage = 0;
        RunWithObservation(main, () =>
        {
            if (stage == 0 && ConnectionText(main) == "Đã kết nối")
            {
                stage++;
                Find<Button>(main, "SalesNavigation").PerformClick();
            }
            if (stage == 1 && main.Controls.Find("SaleList", true).SingleOrDefault() is DataGridView { Rows.Count: 1 } first)
            {
                Assert.Contains("BH-2026-000001", SaleGridText(first));
                Capture(main, "t09-sales-list");
                Find<TextBox>(main, "SaleSearch").Text = "KH-T09";
                Find<ComboBox>(main, "SaleStatus").SelectedIndex = 1;
                SetSaleListDate(Find<DateTimePicker>(main, "SaleFrom"), SaleTestDate.AddDays(-1));
                SetSaleListDate(Find<DateTimePicker>(main, "SaleTo"), SaleTestDate);
                stage++;
                Find<Button>(main, "SaleFind").PerformClick();
            }
            if (stage == 2 && queries.Count >= 2 && Find<Button>(main, "SaleNext").Enabled)
            {
                Assert.Contains("docType=sale", queries[^1], StringComparison.OrdinalIgnoreCase);
                Assert.Contains("search=KH-T09", queries[^1]);
                Assert.Contains("status=0", queries[^1]);
                Assert.Contains("fromDate=2026-12-22", queries[^1]);
                Assert.Contains("toDate=2026-12-23", queries[^1]);
                stage++;
                Find<Button>(main, "SaleNext").PerformClick();
            }
            if (stage == 3 && Find<Button>(main, "SalePrevious").Enabled)
            {
                Assert.Contains("page=2", queries[^1]);
                Assert.Contains("Nháp", SaleGridText(Find<DataGridView>(main, "SaleList")), StringComparison.OrdinalIgnoreCase);
                stage++;
                Find<Button>(main, "SaleRefresh").PerformClick();
            }
            if (stage == 4 && queries.Count >= 4 && Find<Button>(main, "SaleOpen").Enabled)
            {
                stage++;
                Find<Button>(main, "SaleOpen").PerformClick();
            }
            if (stage != 5 || details == 0 ||
                Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Name == "SaleEditor" && form.Visible) is not { } detail)
                return false;
            if (!Find<Button>(detail, "SalePost").Enabled) return false;
            Assert.Contains(SaleTestCustomer.FullName, Find<ComboBox>(detail, "SaleCustomer").Text);
            detail.Close();
            return true;
        });
    });

    [Fact]
    public Task SalesMenuNeedsSalePostPermission() => RunStaAsync(() =>
    {
        var profile = Profile with { PermissionCodes = ["CatalogRead"] };
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/api/v1/auth/me"
                ? Json(profile)
                : SaleFixtureRead(request))));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile);
        RunWithObservation(main, () =>
        {
            if (ConnectionText(main) != "Đã kết nối") return false;
            Assert.Empty(main.Controls.Find("SalesNavigation", true));
            Assert.Empty(main.Controls.Find("SaleAdd", true));
            return true;
        });
    });

    [Fact]
    public Task SalesListBlocksNewInvoiceUntilPendingPostIsFound() => RunStaAsync(() =>
    {
        var recovery = new SalePostRecovery { Pending = new(41, Guid.NewGuid(), SaleTestVersion) };
        var documentReads = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            if (request.RequestUri!.AbsolutePath == "/api/v1/documents/41")
            {
                documentReads++;
                return Task.FromResult(Json(SaleTestPosted));
            }
            Assert.Equal("/api/v1/documents", request.RequestUri.AbsolutePath);
            return Task.FromResult(Json(new PagedResult<SaleDocumentResponse>([SaleTestPosted], 1, 50, 1)));
        }));
        using var form = new Form { Size = new Size(1050, 680) };
        var sales = new SalesPage(new SessionManager(transport, Endpoint, FreshTokens()), recovery, _ => Task.CompletedTask);
        form.Controls.Add(sales);
        form.Shown += (_, _) => sales.UpdateConnection(true);
        var stage = 0;
        RunWithObservation(form, () =>
        {
            var add = Find<Button>(form, "SaleAdd");
            var lookup = Find<Button>(form, "SaleRecover");
            if (stage == 0 && lookup.Enabled && lookup.Visible)
            {
                Assert.False(add.Enabled);
                add.PerformClick();
                Assert.Equal(0, documentReads);
                stage++;
                lookup.PerformClick();
            }
            else if (stage == 1 && Application.OpenForms.Cast<Form>()
                         .SingleOrDefault(window => window.Name == "SaleEditor" && window.Visible) is { } editor)
            {
                Assert.Equal(1, documentReads);
                Assert.Contains(SaleTestPosted.Number!, Find<Label>(editor, "SaleHeading").Text);
                Assert.True(Find<DataGridView>(editor, "SaleLines").ReadOnly);
                stage++;
                editor.Close();
            }
            else if (stage == 2 && add.Enabled)
            {
                Assert.False(lookup.Visible);
                Assert.Null(recovery.Pending);
                return true;
            }
            return false;
        });
    });

    [Theory]
    [InlineData(240000, 0)]
    [InlineData(180000, 60000)]
    [InlineData(0, 240000)]
    public Task SalesDraftSavesFullPartialOrCreditPayment(int paid, int outstanding) => RunStaAsync(() =>
    {
        var writes = new List<SaleDraftRequest>();
        var reads = 0;
        var saved = SaleTestDraft with
        {
            RowVersion = SaleTestNewVersion, PaidAmount = paid, OutstandingAmount = outstanding,
            CashAccountId = paid > 0 ? 5 : null, Note = "Nháp đã lưu"
        };
        using var transport = new AuthenticationClient(new TestHandler(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath != "/api/v1/documents/41") return SaleFixtureRead(request);
            if (request.Method == HttpMethod.Patch)
            {
                var body = await request.Content!.ReadFromJsonAsync<SaleDraftRequest>(cancellationToken: ct);
                writes.Add(Assert.IsType<SaleDraftRequest>(body));
            }
            else
            {
                reads++;
            }
            return Json(saved);
        }));
        using var editor = SaleFixtureEditor(transport, SaleTestDraft);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            if (stage == 0 && Find<Button>(editor, "SalePost").Enabled)
            {
                Find<TextBox>(editor, "SalePaid").Text = paid.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Find<TextBox>(editor, "SaleNote").Text = "Nháp đã lưu";
                Assert.False(Find<Button>(editor, "SalePost").Enabled);
                stage++;
                Find<Button>(editor, "SaleSave").PerformClick();
            }
            if (stage == 1 && writes.Count == 1 && Find<Button>(editor, "SalePost").Enabled)
            {
                var body = Assert.Single(writes);
                Assert.Equal(SaleTestVersion, body.ExpectedVersion);
                Assert.Equal(2L, body.PartnerId);
                Assert.Equal((decimal)paid, body.PaidAmount);
                Assert.Equal(paid > 0 ? 5L : (long?)null, body.CashAccountId);
                Assert.Equal(4m, Assert.Single(body.Lines).Quantity);
                stage++;
                Find<Button>(editor, "SaleReload").PerformClick();
            }
            if (stage == 2 && reads == 1 && Find<Button>(editor, "SalePost").Enabled)
            {
                Assert.Equal("Nháp đã lưu", Find<TextBox>(editor, "SaleNote").Text);
                Find<TextBox>(editor, "SaleNote").AppendText(" lần hai");
                stage++;
                Find<Button>(editor, "SaleSave").PerformClick();
            }
            if (stage != 3 || writes.Count != 2 || !Find<Button>(editor, "SalePost").Enabled) return false;
            Assert.Equal(SaleTestNewVersion, writes[1].ExpectedVersion);
            Assert.Equal((decimal)outstanding, saved.Total - writes[1].PaidAmount);
            return true;
        });
    });

    [Fact]
    public Task SalesDraftCreatesWithBarcodeAndRejectsUnderpaidWalkIn() => RunStaAsync(() =>
    {
        var productTerms = new List<string>();
        var customerTerms = new List<string>();
        var writes = new List<SaleDraftRequest>();
        using var transport = new AuthenticationClient(new TestHandler(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var query = Uri.UnescapeDataString(request.RequestUri.Query);
            if (path == "/api/v1/products" && query.Contains("search=", StringComparison.Ordinal)) productTerms.Add(query);
            if (path == "/api/v1/partners" && query.Contains("search=", StringComparison.Ordinal)) customerTerms.Add(query);
            if (path == "/api/v1/documents" && request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadFromJsonAsync<SaleDraftRequest>(cancellationToken: ct);
                writes.Add(Assert.IsType<SaleDraftRequest>(body));
                return Json(SaleTestDraft with { PartnerId = null, PartnerName = "Khách lẻ", PartnerAddress = null,
                    Subtotal = 60_000, Total = 60_000, PaidAmount = 60_000, OutstandingAmount = 0,
                    Lines = [SaleTestDraft.Lines[0] with { Quantity = 1, QuantityBase = 1, GrossAmount = 60_000, NetAmount = 60_000 }] });
            }
            return SaleFixtureRead(request);
        }));
        using var editor = SaleFixtureEditor(transport, null);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var grid = Find<DataGridView>(editor, "SaleLines");
            var search = Find<TextBox>(editor, "SaleProductSearch");
            var customer = Find<ComboBox>(editor, "SaleCustomer");
            var save = Find<Button>(editor, "SaleSave");
            if (stage == 0 && Find<Button>(editor, "SalePartnerFind").Enabled)
            {
                Find<TextBox>(editor, "SalePartnerSearch").Text = SaleTestCustomer.Phone!;
                stage++;
                Find<Button>(editor, "SalePartnerFind").PerformClick();
            }
            if (stage == 1 && customerTerms.Count > 0 && Find<Button>(editor, "SalePartnerFind").Enabled)
            {
                Assert.Contains("partnerRole=customer", customerTerms[0]);
                Assert.Contains("search=0900000009", customerTerms[0]);
                var index = Enumerable.Range(0, customer.Items.Count)
                    .Single(i => customer.GetItemText(customer.Items[i])?.Contains(SaleTestCustomer.FullName) == true);
                customer.SelectedIndex = index;
                Assert.Contains(SaleTestCustomer.Address!, Find<Control>(editor, "SaleAddress").Text);
                customer.SelectedIndex = Enumerable.Range(0, customer.Items.Count)
                    .Single(i => customer.GetItemText(customer.Items[i])?.Contains("Khách lẻ", StringComparison.OrdinalIgnoreCase) == true);
                search.Focus();
                search.Text = "123456789";
                stage++;
                SendSaleTextEnter(search);
            }
            if (stage == 2 && grid.Rows.Count == 1 && save.Enabled)
            {
                Assert.Contains(productTerms, value => value.Contains("123456789"));
                Assert.Equal(6L, grid.Rows[0].Cells["unit"].Value);
                Assert.Equal(SaleTestProduct.Name, grid.Rows[0].Cells["name"].ToolTipText);
                var cash = Find<ComboBox>(editor, "SaleCash");
                cash.SelectedIndex = cash.Items.Count - 1;
                Find<TextBox>(editor, "SalePaid").Text = "1";
                stage++;
                save.PerformClick();
            }
            if (stage == 3 && Find<Label>(editor, "SaleEditorNotice").Text.Contains("khách lẻ", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Empty(writes);
                Find<TextBox>(editor, "SalePaid").Text = "60000";
                stage++;
                SendSaleKey(editor, Keys.Control | Keys.S);
            }
            if (stage != 4 || writes.Count != 1 || !Find<Button>(editor, "SalePost").Enabled) return false;
            var created = Assert.Single(writes);
            Assert.Null(created.PartnerId);
            Assert.Null(created.ExpectedVersion);
            Assert.Equal("sale", created.DocType, ignoreCase: true);
            Assert.Equal(60_000m, created.PaidAmount);
            Assert.Equal(5L, created.CashAccountId);
            Assert.Equal(1m, Assert.Single(created.Lines).Quantity);
            return true;
        });
    });

    private static SaleEditor SaleFixtureEditor(AuthenticationClient transport, SaleDocumentResponse? document)
    {
        var editor = new SaleEditor(new SessionManager(transport, Endpoint, FreshTokens()), new(), document, CancellationToken.None);
        editor.UpdateConnection(true);
        return editor;
    }

    [Fact]
    public Task SalesUnitsStockPromotionDiscountAndKeyboardKeepPreviewConsistent() => RunStaAsync(() =>
    {
        using var transport = new AuthenticationClient(new TestHandler((request, _) => Task.FromResult(SaleFixtureRead(request))));
        using var editor = SaleFixtureEditor(transport, SaleTestDraft);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var grid = Find<DataGridView>(editor, "SaleLines");
            var summary = Find<Label>(editor, "SaleTotals");
            if (stage == 0 && Find<Button>(editor, "SalePost").Enabled && summary.Text.Contains("90.000"))
            {
                Assert.Contains("240.000", summary.Text);
                Assert.Contains("60.000", summary.Text);
                Assert.Contains("30.000", summary.Text);
                Assert.Contains("Nợ dự kiến: 90.000", summary.Text);
                Capture(editor, "t09-sale-editor-draft");
                var search = Find<TextBox>(editor, "SaleProductSearch");
                SendSaleKey(editor, Keys.F3);
                Assert.True(Find<TextBox>(editor, "SalePartnerSearch").ContainsFocus);
                SendSaleKey(editor, Keys.F2);
                Assert.True(search.ContainsFocus);
                Assert.True(editor.SelectNextControl(search, forward: true, tabStopOnly: true, nested: true, wrap: true));
                Assert.False(search.ContainsFocus);
                Assert.True(editor.SelectNextControl(editor.ActiveControl, forward: false, tabStopOnly: true, nested: true, wrap: true));
                Assert.True(search.ContainsFocus);
                search.Text = "987654321";
                stage++;
                SendSaleTextEnter(search);
            }
            if (stage == 1 && grid.Rows.Count == 2 && Find<Button>(editor, "SaleSave").Enabled)
            {
                Assert.True(grid.EndEdit());
                var row = grid.Rows[1];
                Assert.Equal(SaleTestProduct.Code, row.Cells["code"].Value);
                Assert.Equal(7L, row.Cells["unit"].Value);
                Assert.Equal(typeof(long), row.Cells["unit"].ValueType);
                Assert.Equal("10", row.Cells["baseQuantity"].FormattedValue?.ToString());
                Assert.Contains("10", row.Cells["unit"].ToolTipText);
                grid.CurrentCell = row.Cells["unit"];
                Assert.True(grid.BeginEdit(true));
                var unit = Assert.IsType<DataGridViewComboBoxEditingControl>(grid.EditingControl);
                unit.SelectedValue = 6L;
                Assert.True(grid.EndEdit());
                Assert.Equal("1", row.Cells["baseQuantity"].FormattedValue?.ToString());
                row.Cells["quantity"].Value = "17";
                row.Cells["promotion"].Value = true;
                Assert.False(Find<Button>(editor, "SalePost").Enabled);
                Find<TextBox>(editor, "SalePaid").Text = "0";
                var mode = Find<ComboBox>(editor, "SaleDiscountType");
                var discount = Find<TextBox>(editor, "SaleDiscount");
                mode.SelectedIndex = 2;
                discount.Text = "10";
                Assert.Contains("216.000", summary.Text);
                mode.SelectedIndex = 1;
                discount.Text = "24000";
                Assert.Contains("216.000", summary.Text);
                Assert.Contains("Dự kiến", summary.Text, StringComparison.OrdinalIgnoreCase);
                stage++;
                Find<Button>(editor, "SaleStockRefresh").PerformClick();
            }
            if (stage != 2 || grid.Rows[0].Cells["available"].FormattedValue?.ToString() != "20" ||
                !Find<Button>(editor, "SaleSave").Enabled) return false;
            var notice = Find<Label>(editor, "SaleStockNotice").Text;
            var stock = grid.Rows[0].Cells["available"];
            Assert.Equal("20", stock.FormattedValue?.ToString());
            Assert.Equal(Color.Firebrick, stock.Style.ForeColor);
            Assert.Contains("21", stock.ToolTipText);
            Assert.Contains("tồn", notice + " " + summary.Text + " " + stock.ToolTipText, StringComparison.OrdinalIgnoreCase);
            editor.WindowState = FormWindowState.Normal;
            editor.Size = editor.MinimumSize;
            AssertSaleActionOnScreen(editor, "SaleSave");
            AssertSaleActionOnScreen(editor, "SaleClose");
            Capture(editor, "t09-sale-editor-compact");
            return true;
        });
    });

    [Fact]
    public Task SalesEditorReportsForbiddenValidationAndStaleConflict() => RunStaAsync(() =>
    {
        var writes = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            if (request.Method != HttpMethod.Patch) return Task.FromResult(SaleFixtureRead(request));
            return Task.FromResult(++writes switch
            {
                1 => new HttpResponseMessage(HttpStatusCode.Forbidden),
                2 => SaleFixtureProblem(HttpStatusCode.UnprocessableEntity, "invalid_sale_discount", "discountAmount"),
                3 => SaleFixtureProblem(HttpStatusCode.Conflict, "stale_row_version", "expectedVersion"),
                _ => throw new InvalidOperationException("Unexpected save")
            });
        }));
        using var editor = SaleFixtureEditor(transport, SaleTestDraft);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var notice = Find<Label>(editor, "SaleEditorNotice");
            var save = Find<Button>(editor, "SaleSave");
            var note = Find<TextBox>(editor, "SaleNote");
            if (stage == 0 && Find<Button>(editor, "SalePost").Enabled)
            {
                note.Text = "Nội dung cần giữ";
                stage++;
                save.PerformClick();
            }
            else if (stage == 1 && writes == 1 && save.Enabled)
            {
                Assert.Contains("quyền", notice.Text, StringComparison.OrdinalIgnoreCase);
                Assert.Equal("Nội dung cần giữ", note.Text);
                stage++;
                save.PerformClick();
            }
            else if (stage == 2 && writes == 2 && save.Enabled)
            {
                Assert.False(string.IsNullOrWhiteSpace(notice.Text));
                Assert.Equal("Nội dung cần giữ", note.Text);
                var errors = typeof(SaleEditor).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Where(field => field.FieldType == typeof(ErrorProvider))
                    .Select(field => (ErrorProvider)field.GetValue(editor)!);
                Assert.Contains(errors, provider => !string.IsNullOrWhiteSpace(provider.GetError(Find<TextBox>(editor, "SaleDiscount"))));
                stage++;
                save.PerformClick();
            }
            else if (stage == 3 && writes == 3 && Find<Button>(editor, "SaleReload").Enabled)
            {
                Assert.False(save.Enabled);
                Assert.False(Find<Button>(editor, "SalePost").Enabled);
                Assert.Equal("Nội dung cần giữ", note.Text);
                return true;
            }
            return false;
        });
    });

    [Fact]
    public Task SalesWriteUnauthorizedInvalidatesSession() => RunStaAsync(() =>
    {
        var writes = 0;
        using var transport = new AuthenticationClient(new TestHandler((request, _) =>
        {
            if (request.Method != HttpMethod.Patch) return Task.FromResult(SaleFixtureRead(request));
            writes++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }));
        var session = new SessionManager(transport, Endpoint, FreshTokens());
        using var editor = new SaleEditor(session, new(), SaleTestDraft, CancellationToken.None);
        editor.UpdateConnection(true);
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        timer.Tick += (_, _) =>
        {
            if (editor.Expired is not null) editor.Close();
            if (writes == 0 && Find<Button>(editor, "SalePost").Enabled)
            {
                Find<TextBox>(editor, "SaleNote").Text = "Nháp thử nghiệm";
                Find<Button>(editor, "SaleSave").PerformClick();
            }
            if (elapsed.Elapsed > TimeSpan.FromSeconds(10)) Application.ExitThread();
        };
        timer.Start();
        Application.Run(editor);
        Assert.Equal(1, writes);
        Assert.IsType<SessionExpiredException>(editor.Expired);
        Assert.Throws<SessionExpiredException>(() => session.GetProfileAsync().GetAwaiter().GetResult());
    });

    [Theory]
    [InlineData("posted")]
    [InlineData("retry")]
    [InlineData("retry-unauthorized")]
    [InlineData("lookup")]
    [InlineData("stock-conflict")]
    public Task SalesPostConfirmationConflictAndRecovery(string scenario) => RunStaAsync(() =>
    {
        var keys = new List<string>();
        var versions = new List<byte[]>();
        var detailReads = 0;
        var confirmCount = 0;
        var defaultConfirmation = 0;
        var rejectConfirmation = true;
        using var transport = new AuthenticationClient(new TestHandler(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/documents/41")
            {
                detailReads++;
                return Json(scenario == "lookup" && keys.Count > 0 ? SaleTestPosted : SaleTestDraft);
            }
            if (path != "/api/v1/documents/41/post") return SaleFixtureRead(request);
            var body = await request.Content!.ReadFromJsonAsync<PostSaleRequest>(cancellationToken: ct);
            versions.Add(Assert.IsType<PostSaleRequest>(body).ExpectedVersion);
            keys.Add(Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            if (scenario == "stock-conflict") return SaleFixtureProblem(HttpStatusCode.Conflict, "sale_stock_insufficient", "lines");
            if (keys.Count == 1 && scenario != "posted") throw new HttpRequestException("Fixture lost response");
            if (scenario == "retry-unauthorized") return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return Json(SaleTestPosted);
        }));
        var recovery = new SalePostRecovery();
        using var editor = new SaleEditor(new SessionManager(transport, Endpoint, FreshTokens()), recovery, SaleTestDraft, CancellationToken.None);
        editor.UpdateConnection(true);
        using var confirm = new System.Windows.Forms.Timer { Interval = 50 };
        confirm.Tick += (_, _) =>
        {
            var window = FindWindow("#32770", "Xác nhận ghi sổ bán hàng");
            if (window == 0) return;
            confirmCount++;
            if (confirmCount == 1)
            {
                const uint getDefaultDialogButton = 0x0400;
                defaultConfirmation = (int)(SendMessage(window, getDefaultDialogButton, 0, 0) & 0xffff);
            }
            SendMessage(window, 0x0111, rejectConfirmation ? 7 : 6, 0);
        };
        confirm.Start();
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var post = Find<Button>(editor, "SalePost");
            var save = Find<Button>(editor, "SaleSave");
            var reload = Find<Button>(editor, "SaleReload");
            var retry = Find<Button>(editor, "SaleRetry");
            var notice = Find<Label>(editor, "SaleEditorNotice");
            if (stage == 0 && post.Enabled)
            {
                var search = Find<TextBox>(editor, "SaleProductSearch");
                Assert.True(search.Focus());
                SendSaleKey(editor, Keys.Control | Keys.Enter);
                Assert.Equal(0, confirmCount);
                Assert.Empty(keys);
                stage++;
                Assert.True(post.Focus());
                SendSaleKey(editor, Keys.Control | Keys.Enter);
            }
            else if (stage == 1 && confirmCount == 1 && post.Enabled)
            {
                const int noButtonId = 7;
                Assert.Equal(noButtonId, defaultConfirmation);
                Assert.Empty(keys);
                stage++;
                rejectConfirmation = false;
                post.PerformClick();
            }
            else if (stage == 2 && keys.Count == 1 && scenario == "stock-conflict" && reload.Enabled)
            {
                Assert.Contains("tồn", notice.Text, StringComparison.OrdinalIgnoreCase);
                Assert.False(retry.Enabled && retry.Visible);
                Assert.False(Find<DataGridView>(editor, "SaleLines").ReadOnly);
                return true;
            }
            else if (stage == 2 && keys.Count == 1 && scenario != "posted" && reload.Enabled && !post.Enabled)
            {
                Assert.False(save.Enabled);
                Assert.Contains("chưa", notice.Text, StringComparison.OrdinalIgnoreCase);
                stage++;
                reload.PerformClick();
            }
            else if (stage == 3 && detailReads > 0 && (scenario is "retry" or "retry-unauthorized") && retry.Enabled && retry.Visible)
            {
                Assert.False(post.Enabled);
                stage++;
                retry.PerformClick();
            }

            if (scenario == "retry-unauthorized" && editor.Expired is not null)
            {
                Assert.Equal(2, keys.Count);
                Assert.Equal(keys[0], keys[1]);
                var pending = Assert.IsType<SalePendingPost>(recovery.Pending);
                Assert.Equal(keys[0], pending.Key.ToString("D"));
                Assert.Equal(SaleTestVersion, pending.Version);
                Assert.False(pending.CheckedDraft);
                return true;
            }

            if (!Find<Label>(editor, "SaleHeading").Text.Contains(SaleTestPosted.Number!, StringComparison.Ordinal)) return false;
            Assert.Equal(scenario == "retry" ? 2 : 1, keys.Count);
            Assert.All(keys, key => Assert.Equal(keys[0], key));
            Assert.All(versions, version => Assert.Equal(SaleTestVersion, version));
            Assert.True(Guid.TryParseExact(keys[0], "D", out _));
            var lines = Find<DataGridView>(editor, "SaleLines");
            Assert.True(lines.ReadOnly);
            Assert.False(save.Enabled);
            Assert.False(post.Enabled);
            Assert.DoesNotContain(lines.Columns.Cast<DataGridViewColumn>(), column => column.Visible &&
                (column.Name.Contains("cost", StringComparison.OrdinalIgnoreCase) ||
                 column.HeaderText.Contains("vốn", StringComparison.OrdinalIgnoreCase)));
            Assert.DoesNotContain("giá vốn", Find<Label>(editor, "SaleTotals").Text, StringComparison.OrdinalIgnoreCase);
            Capture(editor, "t09-sale-posted-" + scenario);
            return true;
        });
    });

    private static void AssertSaleActionOnScreen(Form editor, string name)
    {
        var action = Find<Button>(editor, name);
        Assert.True(action.Visible);
        Assert.True(editor.RectangleToScreen(editor.ClientRectangle).Contains(action.RectangleToScreen(action.ClientRectangle)),
            $"Action {name} is clipped");
    }

    private static void SendSaleTextEnter(TextBox field) => SendSaleKey(field, Keys.Enter);

    private static void SendSaleKey(Control control, Keys keys)
    {
        var key = new KeyEventArgs(keys);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(control, [key]);
        Assert.True(key.Handled || key.SuppressKeyPress);
    }

    private static string SaleGridText(DataGridView grid) => string.Join(" ",
        grid.Rows.Cast<DataGridViewRow>().SelectMany(row => row.Cells.Cast<DataGridViewCell>())
            .Select(cell => cell.FormattedValue?.ToString()));

    private static void SetSaleListDate(DateTimePicker picker, DateOnly value)
    {
        picker.Value = value.ToDateTime(TimeOnly.MinValue);
        picker.Checked = true;
    }

    private static HttpResponseMessage SaleFixtureRead(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.StartsWith("/health/", StringComparison.Ordinal)) return new(HttpStatusCode.OK);

        return path switch
        {
            "/api/v1/auth/me" => Json(Profile),
            "/api/v1/documents/41" => Json(SaleTestDraft),
            "/api/v1/partners" => SaleFixturePage<PartnerResponse>(SaleTestCustomer),
            "/api/v1/partners/2" => Json(SaleTestCustomer),
            "/api/v1/warehouses" => SaleFixturePage<CatalogItem>(new CatalogItem(4, "KHO-T09", "Kho thử nghiệm", true, SaleTestVersion, IsDefault: true)),
            "/api/v1/units" => SaleFixturePage<CatalogItem>(new(6, "CHAI", "Chai", true, SaleTestVersion), new(7, "THUNG", "Thùng", true, SaleTestVersion)),
            "/api/v1/cash-accounts" => SaleFixturePage<CatalogItem>(new CatalogItem(5, "TM", "Tiền mặt thử nghiệm", true, SaleTestVersion, Method: 1)),
            "/api/v1/products" => SaleFixturePage<ProductResponse>(SaleTestProduct),
            "/api/v1/products/3" => Json(SaleTestProduct),
            "/api/v1/stock/availability" => Json(new StockAvailabilityResponse(4, 3, 20, DateTimeOffset.UnixEpoch)),
            "/api/v1/documents/sale-customer-debt" => Json(new SaleCustomerDebtResponse(2, 30_000m, DateTimeOffset.UnixEpoch)),
            _ => throw new InvalidOperationException("Unexpected request " + request.Method + " " + path)
        };
    }

    private static HttpResponseMessage SaleFixturePage<T>(params T[] items) =>
        Json(new PagedResult<T>(items, 1, 200, items.Length));

    private static HttpResponseMessage SaleFixtureProblem(HttpStatusCode status, string code, string field) =>
        new(status)
        {
            Content = JsonContent.Create(new
            {
                code,
                fieldErrors = new Dictionary<string, string[]> { [field] = [code] }
            }, mediaType: new System.Net.Http.Headers.MediaTypeHeaderValue("application/problem+json"))
        };
}
