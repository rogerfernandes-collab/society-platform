using Npgsql;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Society.Api.Endpoints;
using Society.Application.Ledger;
using Society.Application.Profiles;
using Society.Domain.Ledger;
using Society.Infrastructure.Ledger;
using Society.Infrastructure.Persistence;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class LedgerPersistenceTests
{
    [PostgresFact]
    public async Task Receipt_DraftPosted_UpdatesReceiptAtomically()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var tenant = Guid.NewGuid(); var cash = Guid.NewGuid(); var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income); await db.OpenYearAsync(tenant, new(2026, 4, 1));
        var work = new PostgresUnitOfWork(db.Data);
        var transactions = new PostgresTransactionStore(work);
        var receipts = new Society.Infrastructure.Receipts.PostgresReceiptStore(work);
        var id = await receipts.StageAsync(new(tenant, "receipt.png", "image/png", [137,80,78,71,13,10,26,10], "owner"), default);
        Guid message;
        await using (var conn = await db.Data.OpenConnectionAsync())
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,false)", conn))
        {
            scope.Parameters.AddWithValue("tenant", tenant.ToString()); await scope.ExecuteNonQueryAsync();
            await using var find = new NpgsqlCommand("SELECT message_id FROM receipt_outbox WHERE receipt_id=@id", conn);
            find.Parameters.AddWithValue("id", id); message = (Guid)(await find.ExecuteScalarAsync())!;
        }
        await receipts.CompleteAsync(tenant, id, message, new(new(2026, 5, 1), 25, "Donation", null, null, 0.8m), null, default);
        var access = new WriteAccess();
        var command = new CreateTransactionDraft(tenant, new(2026, 5, 1), TransactionKind.Income, 25, "Donation", cash, null, [new(income, 25)]);
        var draft = await new Society.Application.Receipts.CreateReceiptDraftHandler(access, receipts, transactions, work)
            .HandleAsync(new(tenant, id, command), "", "owner", default);
        Assert.NotNull(draft);
        var version = (await transactions.GetAsync(tenant, draft.Value, default))!.Summary.Version;
        await new PostTransactionHandler(access, transactions, new PostgresLedgerPostingStore(work), work, receipts)
            .HandleAsync(new(tenant, draft.Value, version), "", default);
        Assert.Equal(Society.Domain.Receipts.ReceiptStatus.Posted, (await receipts.GetAsync(tenant, id, "owner", false, default))!.Summary.Status);
    }
    [PostgresFact]
    public async Task Receipt_Read_EnforcesTenantAndUploaderVisibility()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var tenant = Guid.NewGuid(); var other = Guid.NewGuid();
        await db.SeedAsync(tenant, Guid.NewGuid(), Guid.NewGuid());
        await db.SeedAsync(other, Guid.NewGuid(), Guid.NewGuid());
        var store = new Society.Infrastructure.Receipts.PostgresReceiptStore(new PostgresUnitOfWork(db.Data));
        var id = await store.StageAsync(new(tenant, "receipt.png", "image/png", [137,80,78,71,13,10,26,10], "owner"), default);
        Assert.NotNull(await store.GetFileAsync(tenant, id, "owner", false, default));
        Assert.Null(await store.GetFileAsync(tenant, id, "other", false, default));
        Assert.NotNull(await store.GetFileAsync(tenant, id, "admin", true, default));
        Assert.Null(await store.GetFileAsync(other, id, "owner", true, default));
        Assert.Null(await store.GetAsync(tenant, id, "other", false, default));
        Assert.Empty(await store.ListAsync(tenant, "other", false, default));
    }
    [PostgresFact]
    public async Task Import_SecondDraftFailure_RollsBackWholeConfirmation()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var tenant = Guid.NewGuid(); var cash = Guid.NewGuid(); var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        var work = new PostgresUnitOfWork(db.Data);
        var transactions = new PostgresTransactionStore(work);
        var imports = new Society.Infrastructure.Imports.PostgresImportStore(work, transactions);
        var batch = await imports.StageFileAsync(new(tenant, "test.csv", "text/csv", [1]), default);
        Guid message;
        await using (var conn = await db.Data.OpenConnectionAsync())
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,false)", conn))
        {
            scope.Parameters.AddWithValue("tenant", tenant.ToString()); await scope.ExecuteNonQueryAsync();
            await using var find = new NpgsqlCommand("SELECT message_id FROM import_outbox WHERE batch_id=@batch", conn);
            find.Parameters.AddWithValue("batch", batch); message = (Guid)(await find.ExecuteScalarAsync())!;
        }
        var input = new Society.Application.Imports.ImportTransactionInput(new(2026, 5, 1), TransactionKind.Income, 25,
            "Donation", cash, null, [new(income, 25)]);
        await imports.CompleteWorkAsync(tenant, batch, message, new([new(1, input, null), new(2, input, null)], null), default);
        await using (var trigger = db.Data.CreateCommand("""
            CREATE FUNCTION fail_second_import() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.row_number=2 AND NEW.status='Imported' THEN RAISE EXCEPTION 'injected'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_second_import BEFORE UPDATE ON import_rows FOR EACH ROW EXECUTE FUNCTION fail_second_import();
            """)) await trigger.ExecuteNonQueryAsync();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => imports.ConfirmAsync(tenant, batch, default));
        Assert.Empty((await transactions.ListAsync(new(tenant), default)).Items);
        Assert.All((await imports.GetAsync(tenant, batch, default))!.Rows, r => Assert.Equal(Society.Domain.Imports.ImportRowStatus.Ready, r.Status));
    }

    [PostgresFact]
    public async Task Import_RepeatCompletionAndForeignTenant_DoesNotDuplicateRows()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var tenant = Guid.NewGuid(); var other = Guid.NewGuid();
        var cash = Guid.NewGuid(); var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        await db.SeedAsync(other, Guid.NewGuid(), Guid.NewGuid());
        var work = new PostgresUnitOfWork(db.Data);
        var transactions = new PostgresTransactionStore(work);
        var imports = new Society.Infrastructure.Imports.PostgresImportStore(work, transactions);
        var batch = await imports.StageFileAsync(new(tenant, "test.csv", "text/csv", [1]), default);
        Guid message;
        await using (var conn = await db.Data.OpenConnectionAsync())
        await using (var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,false)", conn))
        {
            cmd.Parameters.AddWithValue("tenant", tenant.ToString()); await cmd.ExecuteNonQueryAsync();
            await using var find = new NpgsqlCommand("SELECT message_id FROM import_outbox WHERE tenant_id=@tenant AND batch_id=@batch", conn);
            find.Parameters.AddWithValue("tenant", tenant); find.Parameters.AddWithValue("batch", batch);
            message = (Guid)(await find.ExecuteScalarAsync())!;
        }
        var input = new Society.Application.Imports.ImportTransactionInput(new(2026, 5, 1), TransactionKind.Income, 25,
            "Donation", cash, null, [new(income, 25)]);
        var result = new Society.Application.Imports.ImportStagingResult([new(1, input, null)], null);
        await imports.CompleteWorkAsync(tenant, batch, message, result, default);
        await imports.CompleteWorkAsync(tenant, batch, message, result, default);
        Assert.Null(await imports.GetAsync(other, batch, default));
        Assert.Single((await imports.GetAsync(tenant, batch, default))!.Rows);
        Assert.Null(await imports.ConfirmAsync(other, batch, default));
        await imports.ConfirmAsync(tenant, batch, default);
        await imports.ConfirmAsync(tenant, batch, default);
        Assert.Single((await transactions.ListAsync(new(tenant), default)).Items);
    }
    [PostgresFact]
    public async Task LedgerMigration_PostingVersion_AppliesReportingIndexOnce()
    {
        await using var db = await LedgerSandbox.CreateAsync(postingVersion: true);
        var migrations = Path.Combine(AppContext.BaseDirectory, "Migrations");
        await LedgerMigrationRunner.ApplyAsync(db.Data, migrations);
        await LedgerMigrationRunner.ApplyAsync(db.Data, migrations);
        await LedgerMigrationRunner.VerifyAsync(db.Data);
        await using var history = db.Data.CreateCommand("SELECT count(*) FROM accounting_ledger_migrations WHERE version='003_reporting_index.sql'");
        Assert.Equal(1L, await history.ExecuteScalarAsync());
    }
    [PostgresFact]
    public async Task ReadReport_PostedAndDraftAcrossTenants_IncludesOnlyOwnPostedAmounts()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var cashA = Guid.NewGuid(); var incomeA = Guid.NewGuid();
        var cashB = Guid.NewGuid(); var incomeB = Guid.NewGuid();
        await db.SeedAsync(a, cashA, incomeA); await db.SeedAsync(b, cashB, incomeB);
        await db.OpenYearAsync(a, new(2026, 4, 1)); await db.OpenYearAsync(b, new(2026, 4, 1));
        var work = new PostgresUnitOfWork(db.Data);
        var store = new PostgresTransactionStore(work);
        var ledger = new PostgresLedgerPostingStore(work);
        var access = new WriteAccess();
        async Task Create(Guid tenant, Guid cash, Guid income, decimal amount, bool post)
        {
            var id = await new CreateTransactionDraftHandler(access, store, work).HandleAsync(
                new(tenant, new(2026, 5, 1), TransactionKind.Income, amount, "Report test", cash, null, [new(income, amount)]), "", default);
            if (post)
            {
                var version = (await store.GetAsync(tenant, id, default))!.Summary.Version;
                await new PostTransactionHandler(access, store, ledger, work).HandleAsync(new(tenant, id, version), "", default);
            }
        }
        await Create(a, cashA, incomeA, 25, true);
        await Create(a, cashA, incomeA, 99, false);
        await Create(b, cashB, incomeB, 80, true);
        var reader = new Society.Infrastructure.Reporting.PostgresFinancialReportReader(db.Data);
        var query = new Society.Application.Reporting.FinancialReportQuery(a,
            Society.Application.Reporting.FinancialReportKind.IncomeExpense, new(2026, 4, 1), new(2026, 6, 1));
        var report = await new Society.Application.Reporting.GetFinancialReportHandler(reader).HandleAsync(query, default);
        Assert.Equal(25m, report.CurrentIncome);
        Assert.DoesNotContain(report.Rows, r => r.AccountId == incomeB);
    }
    [PostgresFact]
    public async Task LedgerMigration_PreviousVersion_PreservesDraftsAndAddsPostingSchema()
    {
        await using var db = await LedgerSandbox.CreateAsync(previousVersion: true);
        var tenant = Guid.NewGuid(); var cash = Guid.NewGuid(); var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        var work = new PostgresUnitOfWork(db.Data);
        var store = new PostgresTransactionStore(work);
        var id = await new CreateTransactionDraftHandler(new WriteAccess(), store, work).HandleAsync(
            new(tenant, new(2026, 5, 1), TransactionKind.Income, 10, "Existing draft", cash, null, [new(income, 10)]), "", default);
        await LedgerMigrationRunner.ApplyAsync(db.Data, Path.Combine(AppContext.BaseDirectory, "Migrations"));
        await LedgerMigrationRunner.ApplyAsync(db.Data, Path.Combine(AppContext.BaseDirectory, "Migrations"));
        await LedgerMigrationRunner.VerifyAsync(db.Data);
        Assert.Equal("Existing draft", (await store.GetAsync(tenant, id, default))!.Summary.Description);
        var year = await new GetFiscalYearHandler(new WriteAccess(), new PostgresLedgerPostingStore(work), work, TimeProvider.System)
            .HandleAsync(new(tenant, new DateOnly(2026, 5, 1)), "", default);
        Assert.False(year!.IsClosed);
        await db.AssertRlsAsync(tenant, Guid.NewGuid());
    }
    [PostgresFact]
    public async Task LedgerHttp_IsolatedTenantsAndConcurrentPosting_ReturnsExpectedProblems()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var cashA = Guid.NewGuid(); var incomeA = Guid.NewGuid();
        var cashB = Guid.NewGuid(); var incomeB = Guid.NewGuid();
        await db.SeedAsync(a, cashA, incomeA); await db.SeedAsync(b, cashB, incomeB);
        await db.OpenYearAsync(a, new(2026, 4, 1)); await db.OpenYearAsync(b, new(2026, 4, 1));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(db.Data);
        builder.Services.AddScoped<PostgresUnitOfWork>();
        builder.Services.AddScoped<Society.Application.IUnitOfWork>(s => s.GetRequiredService<PostgresUnitOfWork>());
        builder.Services.AddScoped<ITransactionStore, PostgresTransactionStore>();
        builder.Services.AddScoped<ILedgerPostingStore, PostgresLedgerPostingStore>();
        builder.Services.AddSingleton<ITenantAccessVerifier>(new TestTenantAccess(a, b));
        builder.Services.AddScoped<CreateTransactionDraftHandler>();
        builder.Services.AddScoped<ReviseTransactionDraftHandler>();
        builder.Services.AddScoped<ListTransactionsHandler>();
        builder.Services.AddScoped<GetTransactionHandler>();
        builder.Services.AddScoped<PostTransactionHandler>();
        builder.Services.AddScoped<ReverseTransactionHandler>();
        builder.Services.AddScoped<GetFiscalYearHandler>();
        builder.Services.AddScoped<CloseFiscalYearHandler>();
        builder.Services.AddScoped<ReopenFiscalYearHandler>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("test", _ => { });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseExceptionHandler(); app.UseStatusCodePages(); app.UseAuthentication(); app.UseAuthorization();
        app.MapTransactionEndpoints(); app.MapLedgerPostingEndpoints();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string root = "/api/v1/accounting/tenants/";
        string Path(Guid tenant) => root + tenant + "/transactions";
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null, uint? version = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (version.HasValue) request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            if (body is not null) request.Content = JsonContent.Create(body);
            return await client.SendAsync(request);
        }
        object Draft(Guid cash, Guid income) => new { date = "2026-05-01", kind = "Income", amount = 25,
            description = "Donation", settlementAccountId = cash, destinationAccountId = (Guid?)null,
            allocations = new[] { new { accountId = income, amount = 25 } } };
        using var createdA = await Send(HttpMethod.Post, Path(a), "a", Draft(cashA, incomeA));
        using var createdB = await Send(HttpMethod.Post, Path(b), "b", Draft(cashB, incomeB));
        Assert.Equal(HttpStatusCode.Created, createdA.StatusCode); Assert.Equal(HttpStatusCode.Created, createdB.StatusCode);
        var idA = (await createdA.Content.ReadFromJsonAsync<Dictionary<string, Guid>>())!["id"];
        var idB = (await createdB.Content.ReadFromJsonAsync<Dictionary<string, Guid>>())!["id"];
        using var forbiddenRead = await Send(HttpMethod.Get, Path(b) + "/" + idB, "a");
        using var forbiddenPost = await Send(HttpMethod.Post, Path(b) + "/" + idB + "/post", "a", version: 1);
        using var missing = await Send(HttpMethod.Get, Path(a) + "/" + idB, "a");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPost.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var invalid = await Send(HttpMethod.Post, Path(a), "a", Draft(cashB, incomeB));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        using var detail = await Send(HttpMethod.Get, Path(a) + "/" + idA, "a");
        var version = uint.Parse(detail.Headers.ETag!.Tag.Trim('"'));

        // Fail after the header and first line have been inserted.
        await using (var fail = db.Data.CreateCommand("""
            CREATE FUNCTION fail_second_line() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.line_number=2 THEN RAISE EXCEPTION 'injected failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_second_line BEFORE INSERT ON journal_lines FOR EACH ROW EXECUTE FUNCTION fail_second_line();
            """)) await fail.ExecuteNonQueryAsync();
        using var failed = await Send(HttpMethod.Post, Path(a) + "/" + idA + "/post", "a", version: version);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await using (var remove = db.Data.CreateCommand("DROP TRIGGER fail_second_line ON journal_lines; DROP FUNCTION fail_second_line()"))
            await remove.ExecuteNonQueryAsync();
        using var afterFailure = await Send(HttpMethod.Get, Path(a) + "/" + idA, "a");
        Assert.Equal(detail.Headers.ETag, afterFailure.Headers.ETag);
        await db.AssertNoTransactionJournalAsync(a, idA);

        var responses = await Task.WhenAll(
            Send(HttpMethod.Post, Path(a) + "/" + idA + "/post", "a", version: version),
            Send(HttpMethod.Post, Path(a) + "/" + idA + "/post", "a", version: version));
        try
        {
            Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.NoContent));
            var conflict = Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.Conflict));
            Assert.Equal("application/problem+json", conflict.Content.Headers.ContentType?.MediaType);
        }
        finally { foreach (var response in responses) response.Dispose(); }
        await app.StopAsync();
    }

    private sealed class TestTenantAccess(Guid a, Guid b) : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) =>
            Task.FromResult<TenantPermission?>((tenantId == a && authorization == "Bearer a") ||
                (tenantId == b && authorization == "Bearer b") ? new(false, "write") : null);
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var token = Request.Headers.Authorization.ToString();
            if (token is not ("Bearer a" or "Bearer b")) return Task.FromResult(AuthenticateResult.NoResult());
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, token)], Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
    [PostgresFact]
    public async Task Migration_drafts_concurrency_isolation_and_rollback()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        await LedgerMigrationRunner.ApplyAsync(db.Data, Path.Combine(AppContext.BaseDirectory, "Migrations"));
        await LedgerMigrationRunner.VerifyAsync(db.Data);
        var tenant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var cash = Guid.NewGuid();
        var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        await db.SeedAsync(other, Guid.NewGuid(), Guid.NewGuid());
        await db.AssertRlsAsync(tenant, other);
        var access = new WriteAccess();
        var work = new PostgresUnitOfWork(db.Data);
        var store = new PostgresTransactionStore(work);
        var command = new CreateTransactionDraft(tenant, new(2026, 5, 1), TransactionKind.Income, 25,
            "Donation", cash, null, [new(income, 25)]);
        var id = await new CreateTransactionDraftHandler(access, store, work).HandleAsync(command, "", default);
        var detail = await store.GetAsync(tenant, id, default);
        Assert.NotNull(detail);
        Assert.Single(detail.Allocations);
        Assert.Null(await store.GetAsync(other, id, default));
        Assert.Empty((await store.ListAsync(new(other), default)).Items);
        Assert.Single((await store.ListAsync(new(tenant), default)).Items);

        async Task<bool> Revise(string description)
        {
            var localWork = new PostgresUnitOfWork(db.Data);
            var handler = new ReviseTransactionDraftHandler(access, new PostgresTransactionStore(localWork), localWork);
            try
            {
                await handler.HandleAsync(new(id, detail.Summary.Version, command with { Description = description }), "", default);
                return true;
            }
            catch (LedgerConflictException) { return false; }
        }
        var outcomes = await Task.WhenAll(Revise("First"), Revise("Second"));
        Assert.Single(outcomes.Where(x => x));
        Assert.Single(outcomes.Where(x => !x));
        var updated = await store.GetAsync(tenant, id, default);
        Assert.NotEqual(detail.Summary.Version, updated!.Summary.Version);

        await Assert.ThrowsAsync<InvalidOperationException>(() => work.ExecuteAsync<bool>(async ct =>
        {
            var setup = (await store.GetDraftSetupAsync(tenant, [cash, income], ct))!;
            var draft = TransactionDraft.Create(tenant, command.Date, command.Kind, Money.Create(25, 2),
                "Rollback", cash, null, [new(income, Money.Create(25, 2))], setup.Precision, setup.Accounts);
            await store.AddDraftAsync(draft, ct);
            throw new InvalidOperationException("Simulated failure");
        }, x => x, default));
        Assert.Single((await store.ListAsync(new(tenant), default)).Items);
    }

    private sealed class WriteAccess : ITenantAccessVerifier
    {
        public bool Admin { get; init; }
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) =>
            Task.FromResult<TenantPermission?>(new(Admin, "write"));
    }

    [PostgresFact]
    public async Task Posting_reversal_and_year_controls_are_atomic_and_versioned()
    {
        await using var db = await LedgerSandbox.CreateAsync();
        var tenant = Guid.NewGuid(); var cash = Guid.NewGuid(); var income = Guid.NewGuid();
        await db.SeedAsync(tenant, cash, income);
        var work = new PostgresUnitOfWork(db.Data);
        var transactions = new PostgresTransactionStore(work);
        var ledger = new PostgresLedgerPostingStore(work);
        var writer = new WriteAccess();
        var admin = new WriteAccess { Admin = true };
        var date = new DateOnly(2026, 5, 1);
        var command = new CreateTransactionDraft(tenant, date, TransactionKind.Income, 25, "Donation", cash, null, [new(income, 25)]);
        var id = await new CreateTransactionDraftHandler(writer, transactions, work).HandleAsync(command, "", default);
        var version = (await transactions.GetAsync(tenant, id, default))!.Summary.Version;
        var post = new PostTransactionHandler(writer, transactions, ledger, work);
        await Assert.ThrowsAsync<LedgerRuleException>(() => post.HandleAsync(new(tenant, id, version), "", default));
        await db.OpenYearAsync(tenant, new(2026, 4, 1));
        await post.HandleAsync(new(tenant, id, version), "", default);
        var posted = (await transactions.GetAsync(tenant, id, default))!.Summary;
        Assert.Equal(TransactionStatus.Posted, posted.Status);
        await Assert.ThrowsAsync<LedgerConflictException>(() => post.HandleAsync(new(tenant, id, version), "", default));
        await Assert.ThrowsAsync<LedgerAccessException>(() =>
            new ReverseTransactionHandler(writer, transactions, ledger, work).HandleAsync(new(tenant, id, posted.Version, date), "", default));
        await new ReverseTransactionHandler(admin, transactions, ledger, work)
            .HandleAsync(new(tenant, id, posted.Version, date.AddDays(1)), "", default);
        Assert.Equal(TransactionStatus.Reversed, (await transactions.GetAsync(tenant, id, default))!.Summary.Status);
        await db.AssertJournalPairAsync(tenant, id);

        var year = await new GetFiscalYearHandler(admin, ledger, work, TimeProvider.System).HandleAsync(new(tenant, date), "", default);
        Assert.NotNull(year);
        var close = new CloseFiscalYearHandler(admin, ledger, work);
        await close.HandleAsync(new(tenant, year.Start, year.Version), "", default);
        var closed = await new GetFiscalYearHandler(admin, ledger, work, TimeProvider.System).HandleAsync(new(tenant, date), "", default);
        Assert.True(closed!.IsClosed);
        var second = await new CreateTransactionDraftHandler(writer, transactions, work).HandleAsync(command, "", default);
        var secondVersion = (await transactions.GetAsync(tenant, second, default))!.Summary.Version;
        await Assert.ThrowsAsync<LedgerRuleException>(() => post.HandleAsync(new(tenant, second, secondVersion), "", default));
        await Assert.ThrowsAsync<LedgerConflictException>(() =>
            new ReopenFiscalYearHandler(close).HandleAsync(new(tenant, year.Start, year.Version), "", default));
        await new ReopenFiscalYearHandler(close).HandleAsync(new(tenant, closed.Start, closed.Version), "", default);
        await post.HandleAsync(new(tenant, second, secondVersion), "", default);
        Assert.Equal(TransactionStatus.Posted, (await transactions.GetAsync(tenant, second, default))!.Summary.Status);
    }

    private sealed class LedgerSandbox(NpgsqlDataSource admin, NpgsqlDataSource data, string schema) : IAsyncDisposable
    {
        public NpgsqlDataSource Data => data;
        public static async Task<LedgerSandbox> CreateAsync(bool previousVersion = false, bool postingVersion = false)
        {
            var cs = Environment.GetEnvironmentVariable("SOCIETY_TEST_POSTGRES")!;
            var admin = NpgsqlDataSource.Create(cs);
            var schema = "ledger_test_" + Guid.NewGuid().ToString("N");
            await using (var create = admin.CreateCommand($"CREATE SCHEMA {schema}")) await create.ExecuteNonQueryAsync();
            var data = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(cs) { SearchPath = schema }.ConnectionString);
            var sandbox = new LedgerSandbox(admin, data, schema);
            try
            {
                await using var baseSchema = data.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "accounting-schema.sql")));
                await baseSchema.ExecuteNonQueryAsync();
                var migrations = Path.Combine(AppContext.BaseDirectory, "Migrations");
                if (previousVersion || postingVersion)
                {
                    await using var previous = data.CreateCommand(await File.ReadAllTextAsync(Path.Combine(migrations, "001_ledger_transactions.sql")));
                    await previous.ExecuteNonQueryAsync();
                    await using var history = data.CreateCommand("""
                        CREATE TABLE accounting_ledger_migrations(version text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now());
                        INSERT INTO accounting_ledger_migrations(version) VALUES ('001_ledger_transactions.sql');
                        """);
                    await history.ExecuteNonQueryAsync();
                    if (postingVersion)
                    {
                        await using var posting = data.CreateCommand(await File.ReadAllTextAsync(Path.Combine(migrations, "002_ledger_posting.sql")));
                        await posting.ExecuteNonQueryAsync();
                        await using var record = data.CreateCommand("INSERT INTO accounting_ledger_migrations(version) VALUES ('002_ledger_posting.sql')");
                        await record.ExecuteNonQueryAsync();
                    }
                }
                else await LedgerMigrationRunner.ApplyAsync(data, migrations);
                return sandbox;
            }
            catch { await sandbox.DisposeAsync(); throw; }
        }

        public async Task SeedAsync(Guid tenant, Guid cash, Guid income)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id',@text,true);
                INSERT INTO accounting_tenants(tenant_id) VALUES (@tenant);
                INSERT INTO tenant_accounting_settings(tenant_id) VALUES (@tenant);
                INSERT INTO ledger_accounts(tenant_id,account_id,code,name,account_type,classification,report_group,is_postable,is_active)
                VALUES (@tenant,@cash,'1110','Cash','asset','cash','cash',true,true),
                       (@tenant,@income,'4110','Donations','income','donations','donations',true,true);
                """, connection, transaction);
            cmd.Parameters.AddWithValue("text", tenant.ToString()); cmd.Parameters.AddWithValue("tenant", tenant);
            cmd.Parameters.AddWithValue("cash", cash); cmd.Parameters.AddWithValue("income", income);
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }

        public async Task OpenYearAsync(Guid tenant, DateOnly start)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id',@text,true);
                INSERT INTO journal_entries(tenant_id,journal_id,entry_kind,entry_date,zero_balances)
                VALUES (@tenant,@id,'opening',@start,true);
                """, connection, transaction);
            cmd.Parameters.AddWithValue("text", tenant.ToString()); cmd.Parameters.AddWithValue("tenant", tenant);
            cmd.Parameters.AddWithValue("id", Guid.NewGuid()); cmd.Parameters.AddWithValue("start", start);
            await cmd.ExecuteNonQueryAsync(); await transaction.CommitAsync();
        }

        public async Task AssertJournalPairAsync(Guid tenant, Guid id)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var context = new NpgsqlCommand("SELECT set_config('app.tenant_id',@text,true)", connection, transaction))
            { context.Parameters.AddWithValue("text", tenant.ToString()); await context.ExecuteNonQueryAsync(); }
            await using var check = new NpgsqlCommand("""
                SELECT count(*) FROM journal_entries original JOIN journal_entries reversal
                  ON reversal.tenant_id=original.tenant_id AND reversal.reverses_journal_id=original.journal_id
                JOIN journal_lines a ON a.tenant_id=original.tenant_id AND a.journal_id=original.journal_id
                JOIN journal_lines b ON b.tenant_id=reversal.tenant_id AND b.journal_id=reversal.journal_id AND b.account_id=a.account_id
                WHERE original.tenant_id=@tenant AND original.transaction_id=@id AND a.debit=b.credit AND a.credit=b.debit
                """, connection, transaction);
            check.Parameters.AddWithValue("tenant", tenant); check.Parameters.AddWithValue("id", id);
            Assert.Equal(2L, await check.ExecuteScalarAsync());
            await transaction.RollbackAsync();
        }

        public async Task AssertNoTransactionJournalAsync(Guid tenant, Guid id)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var context = new NpgsqlCommand("SELECT set_config('app.tenant_id',@text,true)", connection, transaction))
            { context.Parameters.AddWithValue("text", tenant.ToString()); await context.ExecuteNonQueryAsync(); }
            await using var count = new NpgsqlCommand("""
                SELECT count(*) FROM journal_entries WHERE tenant_id=@tenant AND transaction_id=@id
                """, connection, transaction);
            count.Parameters.AddWithValue("tenant", tenant); count.Parameters.AddWithValue("id", id);
            Assert.Equal(0L, await count.ExecuteScalarAsync());
            await transaction.RollbackAsync();
        }

        public async Task AssertRlsAsync(Guid tenant, Guid other)
        {
            await using var connection = await data.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var role = new NpgsqlCommand("SELECT rolsuper FROM pg_roles WHERE rolname=current_user", connection, transaction))
            {
                // Superusers bypass FORCE RLS. Use PostgreSQL's read-all-data role for the check.
                if ((bool)(await role.ExecuteScalarAsync())!)
                {
                    await using var restrict = new NpgsqlCommand("SET LOCAL ROLE pg_read_all_data", connection, transaction);
                    await restrict.ExecuteNonQueryAsync();
                }
            }
            await using (var tenantContext = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)", connection, transaction))
            { tenantContext.Parameters.AddWithValue("tenant", tenant.ToString()); await tenantContext.ExecuteNonQueryAsync(); }
            await using var counts = new NpgsqlCommand("SELECT count(*) FROM ledger_accounts WHERE tenant_id=@tenant", connection, transaction);
            counts.Parameters.AddWithValue("tenant", tenant);
            Assert.Equal(2L, await counts.ExecuteScalarAsync());
            counts.Parameters["tenant"].Value = other;
            Assert.Equal(0L, await counts.ExecuteScalarAsync());
            await transaction.RollbackAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await data.DisposeAsync();
            try { await using var drop = admin.CreateCommand($"DROP SCHEMA {schema} CASCADE"); await drop.ExecuteNonQueryAsync(); }
            finally { await admin.DisposeAsync(); }
        }
    }
}
