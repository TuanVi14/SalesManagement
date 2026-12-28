using System.Net;
using System.Net.Http.Json;
using SalesManagement.Contracts.Catalog;
using SalesManagement.Contracts.Common;
using SalesManagement.Contracts.Returning;
using SalesManagement.Desktop.Forms.Dashboard;
using SalesManagement.Desktop.Forms.Returning;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed partial class WinFormsSmokeTests
{
    private static readonly DateOnly ReturnUiDate = new(2026, 12, 26);
    private static readonly byte[] ReturnUiVersion = [0, 0, 0, 0, 0, 0, 0, 1];
    private static readonly byte[] ReturnUiPostedVersion = [0, 0, 0, 0, 0, 0, 0, 2];

    [Theory]
    [InlineData("sale", 120000, 0)]
    [InlineData("sale", 60000, 60000)]
    [InlineData("purchase", 120000, 0)]
    [InlineData("purchase", 60000, 60000)]
    public Task ReturnEditorPreviewsAndPostsSettlement(string kind, int debt, int refund) => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture(kind, debt, refund);
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        var confirmations = 0;
        using var editor = ReturnTestEditor(transport, fixture, new(), true, true, _ => ++confirmations > 1);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var preview = Find<Button>(editor, "ReturnPreview");
            var post = Find<Button>(editor, "ReturnPost");
            var grid = Find<DataGridView>(editor, "ReturnLines");
            if (stage == 0 && preview.Enabled && grid.Rows.Count > 0)
            {
                Assert.Contains("Tên hàng snapshot", SaleGridText(grid));
                Assert.Contains("Thùng gốc", SaleGridText(grid));
                stage++;
                preview.PerformClick();
            }
            if (stage == 1 && fixture.Previews.Count > 0 && preview.Enabled)
            {
                Assert.Equal(2m, Assert.Single(fixture.Previews[^1].Lines).Quantity);
                Assert.Contains("120.000", Find<Label>(editor, "ReturnTotal").Text);
                Assert.Contains(debt == 120_000 ? "120.000" : "60.000", Find<Label>(editor, "ReturnDebtReduction").Text);
                Assert.Contains(refund == 0 ? "0" : "60.000", Find<Label>(editor, "ReturnRefund").Text);
                if (refund > 0)
                {
                    var cash = Find<ComboBox>(editor, "ReturnCash");
                    var index = Enumerable.Range(0, cash.Items.Count).Single(i => cash.GetItemText(cash.Items[i])!.Contains("Quỹ tiền mặt QA"));
                    cash.SelectedIndex = index;
                }
                stage++;
            }
            if (stage == 2 && post.Enabled)
            {
                stage++;
                post.PerformClick();
            }
            if (stage == 3 && confirmations == 1 && post.Enabled)
            {
                Assert.Empty(fixture.Posts);
                stage++;
                post.PerformClick();
            }
            if (stage != 4 || !fixture.IsPosted || !grid.ReadOnly) return false;
            var (key, input) = Assert.Single(fixture.Posts);
            Assert.True(Guid.TryParseExact(key, "D", out _));
            Assert.Equal(ReturnUiVersion, input.ExpectedVersion);
            Assert.Equal(refund > 0 ? 5L : (long?)null, input.CashAccountId);
            Assert.Equal((decimal)refund, input.ConfirmedRefundAmount.GetValueOrDefault());
            Assert.False(post.Enabled);
            Assert.False(Find<Button>(editor, "ReturnSave").Enabled);
            if (kind == "purchase")
                Assert.Contains("30.000", Find<Label>(editor, "ReturnVariance").Text);
            Capture(editor, $"t10-return-{kind}-{debt}-{refund}");
            return true;
        });
    });

    [Theory]
    [InlineData("sale", false, false)]
    [InlineData("sale", true, false)]
    [InlineData("purchase", false, false)]
    [InlineData("purchase", false, true)]
    public Task ReturnMenuUsesPermissions(string kind, bool sale, bool purchase) => RunStaAsync(() =>
    {
        List<string> permissions = ["CatalogRead"];
        if (sale) permissions.Add("SaleReturnPost");
        if (purchase) permissions.Add("PurchaseReturnPost");
        var profile = Profile with { PermissionCodes = permissions.ToArray() };
        var fixture = new ReturnUiFixture(kind, 0, 0);
        using var transport = new AuthenticationClient(new TestHandler((request, ct) =>
            request.RequestUri!.AbsolutePath == "/api/v1/auth/me" ? Task.FromResult(Json(profile)) : fixture.SendAsync(request, ct)));
        using var main = new MainForm(transport, new SessionManager(transport, Endpoint, FreshTokens()), profile,
            pollIntervalMilliseconds: 150);
        var opening = false;
        RunWithObservation(main, () =>
        {
            if (ConnectionText(main) != "Đã kết nối") return false;
            if (!sale && !purchase)
            {
                Assert.Empty(main.Controls.Find("ReturnsNavigation", true));
                return true;
            }
            if (!opening)
            {
                opening = true;
                Find<Button>(main, "ReturnsNavigation").PerformClick();
            }
            if (main.Controls.Find("ReturnKinds", true).SingleOrDefault() is not TabControl kinds) return false;
            Assert.Equal(sale, kinds.TabPages.ContainsKey("SaleReturnTab"));
            Assert.Equal(purchase, kinds.TabPages.ContainsKey("PurchaseReturnTab"));
            return true;
        });
    });

    [Fact]
    public Task ReturnListKeepsFiltersOnNextPage() => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture("purchase", 120_000m, 0) { IsPosted = true, HasSecondPage = true };
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        using var form = new Form { Size = new Size(1150, 730) };
        using var page = new ReturnPage(new SessionManager(transport, Endpoint, FreshTokens()), fixture.Kind,
            new ReturnPostRecovery(), true, true, failure => throw failure);
        form.Controls.Add(page);
        form.Shown += (_, _) => page.UpdateConnection(true);
        var stage = 0;
        RunWithObservation(form, () =>
        {
            var next = Find<Button>(form, "ReturnNext");
            var previous = Find<Button>(form, "ReturnPrevious");
            var grid = Find<DataGridView>(form, "ReturnList");
            if (stage == 0 && grid.Rows.Count == 1 && next.Enabled)
            {
                Assert.Contains(fixture.ReturnNumber, SaleGridText(grid));
                Find<TextBox>(form, "ReturnSearch").Text = fixture.ReturnNumber;
                Find<ComboBox>(form, "ReturnStatus").SelectedIndex = 2;
                SetSaleListDate(Find<DateTimePicker>(form, "ReturnFrom"), ReturnUiDate.AddDays(-1));
                SetSaleListDate(Find<DateTimePicker>(form, "ReturnTo"), ReturnUiDate);
                stage++;
                Find<Button>(form, "ReturnFind").PerformClick();
            }
            if (stage == 1 && fixture.ListQueries.Count == 2 && next.Enabled)
            {
                stage++;
                next.PerformClick();
            }
            if (stage != 2 || !previous.Enabled) return false;
            Assert.Contains("page=2&", fixture.ListQueries[^1]);
            Assert.Contains($"search={fixture.ReturnNumber}", fixture.ListQueries[^1]);
            Assert.Contains("status=1", fixture.ListQueries[^1]);
            Assert.Contains("fromDate=2026-12-25", fixture.ListQueries[^1]);
            Assert.Contains("toDate=2026-12-26", fixture.ListQueries[^1]);
            return true;
        });
    });

    [Fact]
    public Task ReturnWithoutCostReadHidesPostedCostAndPurchaseVariance() => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture("purchase", 120_000m, 0) { IsPosted = true };
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        using var editor = ReturnTestEditor(transport, fixture, new(), false, false, _ => true);
        RunWithObservation(editor, () =>
        {
            var grid = Find<DataGridView>(editor, "ReturnLines");
            if (grid.Rows.Count == 0) return false;
            Assert.True(grid.ReadOnly);
            Assert.DoesNotContain(grid.Columns.Cast<DataGridViewColumn>(), column => column.Visible &&
                (column.Name.Contains("cost", StringComparison.OrdinalIgnoreCase) ||
                 column.HeaderText.Contains("vốn", StringComparison.OrdinalIgnoreCase)));
            Assert.DoesNotContain(editor.Controls.Find("ReturnVariance", true), control => control.Visible);
            Assert.False(Find<Button>(editor, "ReturnPost").Enabled);
            return true;
        });
    });

    [Theory]
    [InlineData("sale")]
    [InlineData("purchase")]
    public Task ReturnPreviewBlocksCashSettlementWithoutExtraPermission(string kind) => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture(kind, 60_000m, 60_000m);
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        using var editor = ReturnTestEditor(transport, fixture, new(), false, false, _ => throw new InvalidOperationException());
        var previewRequested = false;
        RunWithObservation(editor, () =>
        {
            var preview = Find<Button>(editor, "ReturnPreview");
            if (!previewRequested && preview.Enabled && Find<DataGridView>(editor, "ReturnLines").Rows.Count > 0)
            {
                previewRequested = true;
                preview.PerformClick();
            }
            if (!previewRequested || fixture.Previews.Count == 0 || !preview.Enabled ||
                !Find<Label>(editor, "ReturnRefund").Text.Contains("60.000", StringComparison.Ordinal)) return false;
            Assert.False(Find<Button>(editor, "ReturnPost").Enabled);
            Assert.Empty(fixture.Posts);
            return true;
        });
    });

    [Fact]
    public Task ReturnPostRechecksSettlementAndRequiresCashForChangedPreview() => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture("sale", 120_000m, 0) { PreviewDebtAfterFirst = 60_000m };
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        var confirmations = 0;
        using var editor = ReturnTestEditor(transport, fixture, new(), true, true, _ =>
        {
            confirmations++;
            return true;
        });
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var preview = Find<Button>(editor, "ReturnPreview");
            var post = Find<Button>(editor, "ReturnPost");
            if (stage == 0 && preview.Enabled && Find<DataGridView>(editor, "ReturnLines").Rows.Count > 0)
            {
                stage++;
                preview.PerformClick();
            }
            if (stage == 1 && fixture.Previews.Count == 1 && post.Enabled)
            {
                stage++;
                post.PerformClick();
            }
            if (stage != 2 || fixture.Previews.Count < 2 || !Find<ComboBox>(editor, "ReturnCash").Enabled) return false;
            Assert.Contains("60.000", Find<Label>(editor, "ReturnRefund").Text);
            Assert.Empty(fixture.Posts);
            Assert.Equal(0, confirmations);
            return true;
        });
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ReturnLostResponseRequiresLookupBeforeExactRetry(bool dropBeforeCommit) => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture("sale", 120_000m, 0)
        {
            DropPostReply = true,
            DropBeforeCommit = dropBeforeCommit
        };
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        var recovery = new ReturnPostRecovery();
        using var editor = ReturnTestEditor(transport, fixture, recovery, true, true, _ => true);
        var stage = 0;
        var readsBeforeLookup = 0;
        RunWithObservation(editor, () =>
        {
            var preview = Find<Button>(editor, "ReturnPreview");
            var post = Find<Button>(editor, "ReturnPost");
            var reload = Find<Button>(editor, "ReturnReload");
            var retry = Find<Button>(editor, "ReturnRetry");
            if (stage == 0 && preview.Enabled && Find<DataGridView>(editor, "ReturnLines").Rows.Count > 0)
            {
                stage++;
                preview.PerformClick();
            }
            if (stage == 1 && post.Enabled)
            {
                stage++;
                post.PerformClick();
            }
            if (stage == 2 && fixture.Posts.Count == 1 && reload.Enabled && !post.Enabled)
            {
                Assert.False(Find<Button>(editor, "ReturnSave").Enabled);
                Assert.False(retry.Visible && retry.Enabled);
                Assert.NotNull(recovery.Pending);
                readsBeforeLookup = fixture.DetailReads;
                stage++;
                reload.PerformClick();
            }
            if (stage == 3 && dropBeforeCommit && fixture.DetailReads > readsBeforeLookup && retry.Visible && retry.Enabled)
            {
                Assert.False(post.Enabled);
                stage++;
                retry.PerformClick();
            }
            if (stage < 3 || fixture.DetailReads <= readsBeforeLookup || !fixture.IsPosted || recovery.Pending is not null ||
                !Find<DataGridView>(editor, "ReturnLines").ReadOnly) return false;
            Assert.Equal(dropBeforeCommit ? 2 : 1, fixture.Posts.Count);
            Assert.All(fixture.Posts, attempt =>
            {
                Assert.Equal(fixture.Posts[0].Key, attempt.Key);
                Assert.Equal(fixture.Posts[0].Input.ExpectedVersion, attempt.Input.ExpectedVersion);
                Assert.Equal(fixture.Posts[0].Input.CashAccountId, attempt.Input.CashAccountId);
                Assert.Equal(fixture.Posts[0].Input.ConfirmedRefundAmount, attempt.Input.ConfirmedRefundAmount);
            });
            return true;
        });
    });

    [Fact]
    public async Task ReturnRetryAfterUnauthorizedKeepsPendingRequestAcrossSessions()
    {
        var fixture = new ReturnUiFixture("purchase", 120_000m, 0) { DropPostReply = true, DropBeforeCommit = true };
        var recovery = new ReturnPostRecovery();
        await RunStaAsync(() =>
        {
            using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
            using var editor = ReturnTestEditor(transport, fixture, recovery, true, true, _ => true);
            var stage = 0;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            using var timer = new System.Windows.Forms.Timer { Interval = 75 };
            timer.Tick += (_, _) =>
            {
                if (editor.Expired is not null || elapsed.Elapsed > TimeSpan.FromSeconds(15))
                {
                    Application.ExitThread();
                    return;
                }
                var preview = Find<Button>(editor, "ReturnPreview");
                var post = Find<Button>(editor, "ReturnPost");
                var reload = Find<Button>(editor, "ReturnReload");
                var retry = Find<Button>(editor, "ReturnRetry");
                if (stage == 0 && preview.Enabled && Find<DataGridView>(editor, "ReturnLines").Rows.Count > 0)
                {
                    stage++;
                    preview.PerformClick();
                }
                if (stage == 1 && post.Enabled)
                {
                    stage++;
                    post.PerformClick();
                }
                if (stage == 2 && fixture.Posts.Count == 1 && reload.Enabled && !post.Enabled)
                {
                    stage++;
                    reload.PerformClick();
                }
                if (stage == 3 && retry.Visible && retry.Enabled)
                {
                    fixture.PostFailure = new HttpResponseMessage(HttpStatusCode.Unauthorized);
                    stage++;
                    retry.PerformClick();
                }
            };
            timer.Start();
            Application.Run(editor);
            Assert.IsType<SessionExpiredException>(editor.Expired);
        });
        Assert.Equal(2, fixture.Posts.Count);
        Assert.NotNull(recovery.Pending);
        fixture.PostFailure = null;
        var previousReads = fixture.DetailReads;
        await RunStaAsync(() =>
        {
            using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
            using var signedInEditor = ReturnTestEditor(transport, fixture, recovery, true, true, _ => true);
            var requestedLookup = false;
            var retried = false;
            RunWithObservation(signedInEditor, () =>
            {
                var reload = Find<Button>(signedInEditor, "ReturnReload");
                var retry = Find<Button>(signedInEditor, "ReturnRetry");
                if (!requestedLookup && reload.Enabled)
                {
                    Assert.False(retry.Enabled && retry.Visible);
                    requestedLookup = true;
                    reload.PerformClick();
                }
                if (requestedLookup && !retried && fixture.DetailReads > previousReads && retry.Enabled && retry.Visible)
                {
                    retried = true;
                    retry.PerformClick();
                }
                if (!fixture.IsPosted || recovery.Pending is not null) return false;
                Assert.Equal(3, fixture.Posts.Count);
                Assert.All(fixture.Posts, attempt =>
                {
                    Assert.Equal(fixture.Posts[0].Key, attempt.Key);
                    Assert.Equal(ReturnUiVersion, attempt.Input.ExpectedVersion);
                });
                return true;
            });
        });
    }

    [Theory]
    [InlineData("purchase", false, 409, "return_stock_insufficient", "Tồn kho không đủ")]
    [InlineData("sale", true, 409, "return_cash_insufficient", "Quỹ không đủ")]
    [InlineData("sale", false, 409, "stale_row_version", "Chứng từ đã thay đổi")]
    [InlineData("sale", true, 403, "return_refund_forbidden", "Cần người có quyền")]
    [InlineData("purchase", false, 422, "return_invalid_business_date", "Ngày trả phải")]
    public Task ReturnPostFailureKeepsDraftAndShowsProblem(string kind, bool hasCash, int status, string code, string notice) => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture(kind, hasCash ? 60_000m : 120_000m, hasCash ? 60_000m : 0)
        {
            PostFailure = SaleFixtureProblem((HttpStatusCode)status, code, code == "stale_row_version" ? "expectedVersion" : "lines")
        };
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        var recovery = new ReturnPostRecovery();
        using var editor = ReturnTestEditor(transport, fixture, recovery, true, true, _ => true);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var preview = Find<Button>(editor, "ReturnPreview");
            var post = Find<Button>(editor, "ReturnPost");
            var reload = Find<Button>(editor, "ReturnReload");
            if (stage == 0 && preview.Enabled && Find<DataGridView>(editor, "ReturnLines").Rows.Count > 0)
            {
                stage++;
                preview.PerformClick();
            }
            if (stage == 1 && post.Enabled && (!hasCash || Find<ComboBox>(editor, "ReturnCash").Enabled))
            {
                if (hasCash)
                {
                    var cash = Find<ComboBox>(editor, "ReturnCash");
                    cash.SelectedIndex = Enumerable.Range(0, cash.Items.Count)
                        .Single(i => cash.GetItemText(cash.Items[i])!.Contains("Quỹ tiền mặt QA"));
                }
                stage++;
                post.PerformClick();
            }
            if (stage != 2 || fixture.Posts.Count != 1 || !reload.Enabled) return false;
            Assert.False(fixture.IsPosted);
            Assert.Null(recovery.Pending);
            Assert.Contains(notice, Find<Label>(editor, "ReturnNotice").Text, StringComparison.OrdinalIgnoreCase);
            return true;
        });
    });

    [Fact]
    public Task ReturnEditorUsesSourceSnapshotAndSavesSelectedQuantityWithKeyboard() => RunStaAsync(() =>
    {
        var fixture = new ReturnUiFixture("sale", 120_000m, 0);
        using var transport = new AuthenticationClient(new TestHandler(fixture.SendAsync));
        using var editor = new ReturnEditor(new SessionManager(transport, Endpoint, FreshTokens()), fixture.Kind,
            new ReturnPostRecovery(), true, true, null, CancellationToken.None, _ => true);
        editor.UpdateConnection(true);
        var stage = 0;
        RunWithObservation(editor, () =>
        {
            var search = Find<TextBox>(editor, "ReturnOriginSearch");
            var find = Find<Button>(editor, "ReturnFindOrigin");
            var choice = Find<ComboBox>(editor, "ReturnOriginChoice");
            var grid = Find<DataGridView>(editor, "ReturnLines");
            var save = Find<Button>(editor, "ReturnSave");
            if (stage == 0 && find.Enabled)
            {
                search.Text = fixture.OriginNumber;
                stage++;
                find.PerformClick();
            }
            if (stage == 1 && choice.Items.Count > 0)
            {
                choice.SelectedIndex = 0;
                stage++;
                Find<Button>(editor, "ReturnSelectOrigin").PerformClick();
            }
            if (stage == 2 && grid.Rows.Count == 1)
            {
                Assert.Contains("Tên hàng snapshot", SaleGridText(grid));
                Assert.Contains("Thùng gốc", SaleGridText(grid));
                var line = grid.Rows[0];
                Assert.Equal("10", line.Cells["ReturnFactor"].FormattedValue?.ToString());
                Assert.Equal("40", line.Cells["ReturnOriginalBase"].FormattedValue?.ToString());
                Assert.Equal("10", line.Cells["ReturnReturnedBase"].FormattedValue?.ToString());
                Assert.Equal("30", line.Cells["ReturnRemainingBase"].FormattedValue?.ToString());
                line.Cells["ReturnQuantity"].Value = "2";
                stage++;
            }
            if (stage == 3 && save.Enabled)
            {
                stage++;
                typeof(ReturnEditor).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(editor, [Message.Create(editor.Handle, 0, 0, 0), Keys.Control | Keys.S]);
            }
            if (stage != 4 || fixture.Drafts.Count != 1) return false;
            var draft = Assert.Single(fixture.Drafts);
            Assert.Equal(fixture.Origin.Id, draft.OriginalDocumentId);
            Assert.Equal(new ReturnLineRequest(51, 2m), Assert.Single(draft.Lines));
            editor.WindowState = FormWindowState.Normal;
            editor.Size = editor.MinimumSize;
            AssertSaleActionOnScreen(editor, "ReturnSave");
            return true;
        });
    });

    private static ReturnEditor ReturnTestEditor(AuthenticationClient transport, ReturnUiFixture fixture, ReturnPostRecovery recovery,
        bool canRefund, bool canReadCost, Func<string, bool> confirm)
    {
        var editor = new ReturnEditor(new SessionManager(transport, Endpoint, FreshTokens()),
            fixture.Kind, recovery, canRefund, canReadCost, fixture.Document(fixture.IsPosted), CancellationToken.None, confirm);
        editor.UpdateConnection(true);
        return editor;
    }

    private sealed class ReturnUiFixture(string kind, decimal debt, decimal refund, bool hasCostRead = true)
    {
        public string Kind => kind;
        public string BasePath => $"/api/v1/documents/returns/{kind}";
        public string DetailPath => BasePath + "/41";
        public string OriginNumber => kind == "sale" ? "BH-2026-000009" : "MH-2026-000009";
        public string ReturnNumber => kind == "sale" ? "TBH-2026-000001" : "TMH-2026-000001";
        public bool IsPosted { get; set; }
        public bool DropPostReply { get; set; }
        public bool DropBeforeCommit { get; set; }
        public bool HasSecondPage { get; set; }
        public decimal? PreviewDebtAfterFirst { get; set; }
        public HttpResponseMessage? PostFailure { get; set; }
        public List<(string Key, PostReturnRequest Input)> Posts { get; } = [];
        public List<ReturnDraftRequest> Drafts { get; } = [];
        public List<ReturnDraftRequest> Previews { get; } = [];
        public List<string> ListQueries { get; } = [];
        public int DetailReads { get; private set; }

        public ReturnOriginSummary Origin => new(40, OriginNumber, ReturnUiDate.AddDays(-1), "Đối tác QA trả hàng", 240_000m);
        private ReturnOriginResponse Source => new(Origin, debt,
            [new(51, 1, 3, "SP-T10", "Tên hàng snapshot ở chứng từ gốc", 7, "Thùng gốc", 4,
                4m, 10m, 40m, 30m, 240_000m, false)]);

        private ReturnLineResponse Line(bool posted) => new(61, 1, 51, 3, "SP-T10",
            "Tên hàng snapshot ở chứng từ gốc", 7, "Thùng gốc", 4, 2m, 10m, 20m, 65_000m,
            false, 130_000m, 10_000m, 120_000m, posted && hasCostRead ? 90_000m : null, posted && hasCostRead ? 4_500m : null);

        public ReturnDocumentResponse Document(bool posted) => new(41, posted ? ReturnNumber : null, posted ? (short)1 : (short)0,
            ReturnUiDate, Origin.Id, 2, Origin.PartnerName, null, 130_000m, 10_000m, 120_000m,
            posted ? debt : 0, posted ? refund : 0, posted && refund > 0 ? 5 : null,
            posted && refund > 0 ? (kind == "sale" ? "PC-2026-000003" : "PT-2026-000004") : null,
            posted ? ReturnUiPostedVersion : ReturnUiVersion, [Line(posted)], posted && hasCostRead && kind == "purchase" ? 30_000m : null);

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            var path = uri.AbsolutePath;
            if (path.StartsWith("/health/", StringComparison.Ordinal)) return new(HttpStatusCode.OK);
            if (path == "/api/v1/cash-accounts")
                return Json(new PagedResult<CatalogItem>([new(5, "TM", "Quỹ tiền mặt QA", true, ReturnUiVersion, Method: 1)], 1, 50, 1));
            if (path == BasePath + "/originals")
                return Json(new PagedResult<ReturnOriginSummary>([Origin], 1, 50, 1));
            if (path == BasePath + "/originals/40") return Json(Source);
            if (path == BasePath && request.Method == HttpMethod.Get)
            {
                ListQueries.Add(Uri.UnescapeDataString(uri.Query));
                var record = Document(IsPosted);
                var page = uri.Query.Contains("page=2&", StringComparison.Ordinal) ? 2 : 1;
                return Json(new PagedResult<ReturnSummary>(
                    [new(record.Id, record.Number, record.Status, record.BusinessDate, Origin.Id, Origin.PartnerName, record.Total)],
                    page, 50, HasSecondPage ? 51 : 1));
            }
            if (path == BasePath + "/preview")
            {
                Previews.Add(Assert.IsType<ReturnDraftRequest>(
                    await request.Content!.ReadFromJsonAsync<ReturnDraftRequest>(cancellationToken: ct)));
                var previewDebt = Previews.Count > 1 ? PreviewDebtAfterFirst ?? debt : debt;
                return Json(new ReturnPreviewResponse(120_000m, 130_000m, 10_000m, previewDebt, previewDebt,
                    120_000m - previewDebt, [Line(false)]));
            }
            if (path == DetailPath && request.Method == HttpMethod.Get)
            {
                DetailReads++;
                return Json(Document(IsPosted));
            }
            if ((path == BasePath && request.Method == HttpMethod.Post) || (path == DetailPath && request.Method == HttpMethod.Patch))
            {
                Drafts.Add(Assert.IsType<ReturnDraftRequest>(
                    await request.Content!.ReadFromJsonAsync<ReturnDraftRequest>(cancellationToken: ct)));
                return Json(Document(false));
            }
            if (path == DetailPath + "/post")
            {
                var key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
                var input = Assert.IsType<PostReturnRequest>(
                    await request.Content!.ReadFromJsonAsync<PostReturnRequest>(cancellationToken: ct));
                Posts.Add((key, input));
                if (PostFailure is not null) return PostFailure;
                if (DropPostReply && Posts.Count == 1)
                {
                    IsPosted = !DropBeforeCommit;
                    throw new HttpRequestException("Fixture lost return response");
                }
                IsPosted = true;
                return Json(Document(true));
            }
            return SaleFixtureRead(request);
        }
    }
}
