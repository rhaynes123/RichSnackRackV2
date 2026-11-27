# Changelog

All notable changes to this project are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

---

## [Unreleased]

### Changed
- **Upgraded to .NET 11 / C# 15.** All four projects (`SnackRack`, `SnackRack.Tests`, `SnackRack.Tests.UI`, `SnackRack.Benchmarks`) bumped from `net10.0` to `net11.0`. Microsoft runtime/EF Core / ASP.NET Identity / Npgsql.EntityFrameworkCore packages bumped from `10.0.x` to `11.0.0`. `Microsoft.VisualStudio.Web.CodeGeneration.Design` pinned to `11.0.0-preview.1.26230.3` (no stable 11 release yet; design-time only). Dockerfile base images bumped to `mcr.microsoft.com/dotnet/aspnet:11.0` and `/sdk:11.0`. C# 15 is picked up automatically from the SDK — no explicit `LangVersion` needed.
- **`RegisterModel`** — swapped `ExecuteSqlInterpolatedAsync` for `ExecuteSqlAsync` (the former is obsolete in EF Core 11). Interpolated-string signature is identical; parameterization is preserved.

### Fixed
- **`OrderCommandBenchmarks`** — reconnected to the new `AddItemToOrderCommand(ApplicationDbContext, ILogger, IDocumentSession)` signature introduced with the Marten event-store work. Benchmark now spins up its own `IDocumentStore` against the Testcontainers Postgres, applies Marten schema, and hands a `LightweightSession` to `AddItemToOrderCommand` per iteration (disposed alongside the EF context in `IterationCleanup`).

### Docs
- **`README.md`** — bumped Framework / ORM / SDK version references from 10 → 11.
- **`AGENTS.md`** — added a **Smoke test (Playwright MCP)** section listing the browser-driven golden path (Postgres prereq → home → Create Order → Add Product → History → log check → teardown) so AI assistants can execute "smoke test it" without re-asking for details.

### Tests
- **`ProductSearchQueryTests`** — new integration test pinning the "semantic search unavailable" branch (LIKE empty + embedding service returns failure): expects empty product list, `"Semantic search is unavailable..."` error message, and a `SemanticUnavailable` SearchLog row. Characterizes current behavior before the `Result<T>` → union refactor.
- **`BackfillEmbeddingsTests`** — four new page-model tests characterizing current behavior ahead of the IEmbeddingGenerator swap: OnGet count matches DB, OnPost happy path populates embedding, OnPost partial failure sets `WarningMessage` and leaves failed products unembedded, OnPost skips inactive products. Mock uses a hot-dim-500 vector to avoid colliding with `MenuSearchTests` in the shared Testcontainers DB.

### Changed
- **`Services/Result.cs` → `Services/EmbeddingResult.cs`** — replaced the generic `Result<T>` success/failure holder with a domain-specific C# 15 discriminated union: `union EmbeddingResult(EmbeddingSuccess, EmbeddingFailure)`, backed by two records (`EmbeddingSuccess(float[] Vector)`, `EmbeddingFailure(string Reason)`). Callers now pattern-match (`if (result is not EmbeddingSuccess success)`) instead of checking a nullable `.IsSuccess` flag, and construct cases by implicit conversion (`return new EmbeddingFailure("...")`). Updated `IEmbeddingService`, `OllamaEmbeddingService`, `ProductSearchQuery`, `BackfillEmbeddings`, and all affected tests (`OllamaEmbeddingServiceTests`, `MenuSearchTests`, `SearchLogTests`, `ProductSearchQueryTests`, `BackfillEmbeddingsTests`). No behavior change — same error messages, same failure paths, same semantic-unavailable fallback. 80/80 tests still green.
- **`OllamaEmbeddingService`** now delegates to `Microsoft.Extensions.AI.IEmbeddingGenerator<string, Embedding<float>>` (provided by the `OllamaSharp` NuGet package) instead of hand-rolling HTTP calls to Ollama. Program.cs registers `OllamaApiClient` as the `IEmbeddingGenerator` implementation (singleton, base URL from `Ollama:BaseUrl`), and `OllamaEmbeddingService` becomes a thin adapter: null/empty guard → `EmbeddingFailure`, delegate to `IEmbeddingGenerator.GenerateVectorAsync` → `EmbeddingSuccess`, catch any exception → `EmbeddingFailure`. Removed the hand-written `OllamaEmbeddingResponse` record, direct `HttpClient`/`JsonException` plumbing, and the `AddHttpClient<IEmbeddingService, OllamaEmbeddingService>()` registration. OllamaSharp calls the current `/api/embed` endpoint, replacing our deprecated `/api/embeddings` call. `OllamaEmbeddingServiceTests` was rewritten against a small `FakeGenerator`; HTTP-plumbing tests (URL assembly, config fallback, specific status codes) dropped since OllamaSharp owns that layer. 77/77 green.
- **`EmbeddingServiceBenchmarks`** and **`ProductSearchBenchmarks`** — updated for the union + `IEmbeddingGenerator` refactor. `EmbeddingServiceBenchmarks` now constructs `OllamaEmbeddingService` with a tiny in-file `FakeGenerator` (mirroring the test double) and returns `Task<EmbeddingResult>`. `ProductSearchBenchmarks` swaps the mocked `Result<float[]>.Success(...)` for an `EmbeddingSuccess` instance. Project builds clean.

### Added
- **GraphQL base plumbing** — installed `HotChocolate.AspNetCore` and `HotChocolate.Data.EntityFramework` (both 16.7.7). `Program.cs` registers `AddGraphQLServer().AddQueryType<Query>()` and maps `/graphql`. Added `SnackRack.GraphQL.Query` with a trivial `hello` resolver. Nitro IDE served at `/graphql` for browser GETs. First of 10 incremental steps toward a GraphQL read + mutation surface over the existing commands/queries.
- **GraphQL Products query** — `Query.products` (`[UsePaging] [UseProjection] [UseFiltering] [UseSorting]`) and `Query.productById(id)`. `SnackRack.GraphQL.ProductType` hides `Product.DescriptionEmbedding` (internal AI vector) and `Product.Orders` (not a sensible outbound traversal). Program.cs enables `.AddProjections().AddFiltering().AddSorting()`. Verified: cursor paging via `{ nodes, pageInfo { hasNextPage, endCursor } }`, filter `where: { name: { contains: "Bar" } }`, sort `order: { price: DESC }`, and the `descriptionEmbedding` field is rejected at query time.
- **GraphQL Reviews query** — `Query.reviewsForProduct(productId)` (`[UsePaging]`) returning Reviews with their Product (via explicit `.Include()`) and a safe `authorDisplayName` field computed from `User.UserName ?? User.Email ?? "anonymous"`. `SnackRack.GraphQL.ReviewType` hides the full `User` nav so Identity internals (password hash, security stamp, etc.) can never leak. Verified: paged connection returns empty `nodes` for products without reviews; the `user` field is rejected at query time.
- **GraphQL authorization** — installed `HotChocolate.AspNetCore.Authorization` and wired `.AddAuthorization()` on the GraphQL server. `[Authorize]` attribute on resolvers now reuses the existing ASP.NET Core Identity cookie policy. Added `Query.me { userId displayName }` as the first authorized resolver, which pulls from the injected `ClaimsPrincipal`. Verified: anonymous call to `me` returns `AUTH_NOT_AUTHENTICATED`; anonymous call to `products` still succeeds.
- **GraphQL Orders queries** — `[Authorize]`-gated `Query.order(id)` (scoped by `Customer.UserId == currentUser.Id`) and `Query.myOrderHistory` (wraps `OrderHistoryQuery`). Added `SnackRack.GraphQL.CustomerType` hiding `UserId`, `Orders`, and `CustomerTypeId` so the customer sub-type only exposes `id/name/email/phoneNumber`. Verified: anonymous calls to both return `AUTH_NOT_AUTHENTICATED`; schema introspection on `Customer` confirms the hidden fields are gone.
- **GraphQL Order mutations with union payloads** — `Mutation.addItemToOrder`, `Mutation.submitOrder`, `Mutation.cancelOrder`, each `[Authorize]`-gated and delegating to the existing `AddItemToOrderCommand` / `SubmitOrderCommand` / `CancelOrderCommand`. `SubmitOrderPayload` union has 5 members (`OrderSubmitted`, `NeedsCustomerInfo`, `OrderNotFound`, `InvalidOrderStatus`, `OrderSubmitFailed`) and `CancelOrderPayload` has 4 (`OrderCancelled`, `OrderNotFound`, `InvalidOrderStatus`, `OrderCancelFailed`), with `OrderNotFound` and `InvalidOrderStatus` shared across both. Resolver pattern-matches the command's enum outcome to the union case, so GraphQL clients get typed failures instead of fishing through `errors[]`.
- **GraphQL semantic-search query** — anonymous `Query.searchProducts(term)` wraps `ProductSearchQuery.ExecuteAsync` and returns a `SemanticSearchPayload` union of `ProductsFound { products }` or `SemanticUnavailable { reason }`. Mirrors the same union-based failure handling we use for order mutations and the C# 15 `EmbeddingResult`. Verified live: `"citrus fruit"` → semantic path → `ProductsFound(Orange)`; `"Snickers"` → LIKE short-circuit → `ProductsFound(Snickers)`.
- **GraphQL Review mutation** — `[Authorize]`-gated `Mutation.createReview(input: { productId, title, comment })` returning a `CreateReviewPayload` union of `ReviewCreated { reviewId }`, `ReviewProductNotFound`, or `ReviewSaveFailed { reason }`. Logic stays inline in the resolver for POC; the Razor `Reviews/Create.cshtml.cs` page is untouched (it has its own inline copy — a future refactor can extract a shared `CreateReviewCommand`). Uses `[ExtendObjectType(typeof(Mutation))]` so the review mutation lives in its own file but still extends the root `Mutation` type.
- **GraphQL error filter + SDL snapshot** — `AddErrorFilter` delegate scrubs connection-string fragments (`Password=`, `Host=`, `Server=`, `Username=`, `User Id=`) out of client-facing error messages. Hot Chocolate's default pipeline already logs unhandled resolver exceptions, so no custom logging wrapper is needed. Full schema (522 lines SDL) exported to `SnackRack/GraphQL/schema.graphql` so schema drift is visible in PR diffs (no automated snapshot test yet — flagged as a later follow-up if CI enforcement is wanted).

### Docs
- **`AGENTS.md`** — new "GraphQL endpoint" section documenting the `/graphql` endpoint, Nitro IDE in Development, auth policy, union-payload clients, error filter, and the `schema.graphql` snapshot convention. Extended the smoke-test checklist with two GraphQL probes: a public `products` query and an anonymous mutation that must return `AUTH_NOT_AUTHENTICATED`. Verified live via the Playwright smoke run.

### Added
- **Marten event store** integrated alongside EF Core (shared `public` schema). Orders now start as event streams: `AddItemToOrderCommand` appends `OrderCreated` + `ItemAddedToOrder` events, and `OrderReadModelProjection` (inline, scoped) keeps the existing EF `orders` / `order_items` tables in sync as a read model. Registered via `AddProjectionWithServices<T>(Inline, Scoped)`. `Submit`, `Cancel`, and `ExpireStale` still write to EF directly for slice 1 (flagged in code with `ponytail:` comments).
- **`OrderAggregate`, `OrderReadModelProjection`, `Events/OrderEvents.cs`** — new event-sourcing types under `Pages/Features/Orders`.

### Fixed
- **`OrderHistoryQuery`** — added missing `Status != Pending && Status != Cancelled` filter to match the query's documented intent and the corresponding integration test.

### Tests
- **`OrderEventStreamTests`** — three integration tests: aggregate state from events, projection populates the EF read model, same-product append increments quantity.
- **`TestDatabaseFixture`** — now builds a mini DI container exposing both `ApplicationDbContext` and Marten's `IDocumentStore` against the shared Testcontainers Postgres.

### Tests
- **`CreateOrderDemoTests`** — headed Playwright demo test that opens a visible Chromium browser with 800 ms slow-mo and walks through selecting two products on the Create Order page. Tagged `[Trait("Category", "Demo")]` so it is excluded from normal test runs; run explicitly with `--filter "Category=Demo"`.
- **`default.runsettings`** — added to `SnackRack.Tests.UI` with `TestCaseFilter=Category!=Demo` (referenced via `VSTestRunSettingsFile` in the `.csproj`) to prevent headed demo tests from running automatically.

### Changed
- **Orders tab navigation** — replaced separate "Order" and "My Orders" nav links with a single "Orders" nav entry; added `_OrdersTabNav.cshtml` partial (Bootstrap `.nav-tabs`) included in both `Create.cshtml` and `History.cshtml` to show the active tab contextually.

### Fixed
- **`OrderHistoryQuery`** — moved `OrderByDescending` to in-memory sort after `ToListAsync`; EF Core could not translate the ordering expression over a `LeftJoin`-projected record type.

### Added
- **`Pages/Features/Orders/History` page** — customer-facing order history showing all submitted/completed orders with their line items. Uses EF Core 10's new `LeftJoin` operator to join `OrderItems` against the current user's `Reviews` in a single query; items with no review show a "Write a review" link, reviewed items show the review title.
- **`OrderHistoryQuery`** — scoped service encapsulating the left-join query; registered in `Program.cs`.
- **"My Orders" nav link** — added to `_Layout.cshtml` between Reviews and Admin.

### Tests
- **`OrderHistoryQueryTests`** — three integration tests covering: reviewed vs unreviewed items in the same order, exclusion of Pending/Cancelled orders, and isolation between users.

### Changed
- **Admin Sales page (`Sales.cshtml` / `Sales.cshtml.cs`)** — removed status filter so all orders (Submitted, Completed, Cancelled) are shown; added server-side pagination (50 per page) with previous/next navigation; added specific `OperationCanceledException` and `DbUpdateException` catch blocks before the general `Exception` fallback; removed the unused `OrderId` positional parameter from `OrderSummary`; display order timestamps in UTC instead of server local time.

- **Admin Sales page** — rebuilt `Sales.cshtml` / `Sales.cshtml.cs` to correctly show orders with their line items (product name, price, quantity, line total, order total), and any reviews left for products in each order (including the reviewer's email). Replaced the incorrect customer-email join with a two-query approach: load orders with customer + items, then load reviews filtered to the product IDs in those orders.

### Added
- **`SnackRack.Benchmarks` project** — new console app (`net10.0`) using BenchmarkDotNet to establish performance baselines for the most computationally important paths.
- **`EmbeddingServiceBenchmarks`** — benchmarks `OllamaEmbeddingService.GetEmbeddingAsync` in-process with a fake `HttpMessageHandler`; measures serialization, result wrapping, and allocations.
- **`ProductSearchBenchmarks`** — benchmarks `ProductSearchQuery.ExecuteAsync` against a Testcontainers PostgreSQL database; covers both the LIKE path (`SearchLike`) and the cosine-distance semantic path (`SearchSemantic`).
- **`OrderCommandBenchmarks`** — benchmarks `AddItemToOrderCommand`, `SubmitOrderCommand`, and `CancelOrderCommand` against a Testcontainers PostgreSQL database; uses `[IterationSetup]` to create a fresh pending order per iteration.
- **Dual run modes** — `dotnet run -c Release` for full statistical analysis; `dotnet run -- --dry` for smoke-test validation using `DebugInProcessConfig`.

### Added — Auto-Cancel Stale Pending Orders
- **`CreatedAt` on `Order`** — `DateTimeOffset` property (maps to `created_at` column) with a default of `DateTimeOffset.UtcNow`; existing rows default to `CURRENT_TIMESTAMP` via migration.
- **`AddOrderCreatedAt` migration** — adds `created_at timestamp with time zone NOT NULL` to the `orders` table with `CURRENT_TIMESTAMP` as the SQL default for existing rows.
- **`ExpireStaleOrdersService`** — `BackgroundService` that runs every hour, bulk-cancels all `Pending` orders older than 24 hours via a single `ExecuteUpdateAsync` call, and logs the count. Exceptions are caught and logged so the loop never crashes.
- **`ExpireStaleOrdersService` registered** in `Program.cs` as a hosted service.
- **`InternalsVisibleTo("SnackRack.Tests")`** added to `SnackRack.csproj` so integration tests can call the `internal` `CancelStaleOrdersAsync` method directly.

### Tests
- **`ExpireStaleOrdersServiceTests`** (4 tests) — covers: old pending order is cancelled, recent pending order is untouched, and non-pending orders (Submitted, Completed) older than 24h are untouched.

### Added
- **`SPEC.md`** files added for all existing features (`Products`, `Orders`, `Customers`, `Reviews`, `Admin`) documenting numbered acceptance criteria, key types, constraints, and page routes as the canonical source of truth for each feature.
- **Spec-driven development workflow** added to `AGENTS.md` — covers `SPEC.md` authoring conventions, test stub pattern (`[Fact(Skip = "spec: not yet implemented")]`), test naming convention, and structured `SCENARIO/GIVEN/WHEN/THEN/SPEC` summary block format.

### Added — Order Cancellation
- **`CancelOrderCommand`** — new command that sets a `Pending` order's status to `Cancelled`; returns typed `CancelOutcome` (`Succeeded`, `NotFound`, `InvalidStatus`, `Failed`).
- **`OnPostCancel` handler** on the `Create` page — delegates to `CancelOrderCommand` and redirects to the Confirmation page on success, or surfaces errors consistently with the existing submit flow.
- **Cancel Order button** added to `Create.cshtml` alongside the Submit button.
- **`CancelOrderCommand` registered** in `Program.cs` as a scoped service.
- **`CancelOrderCommandTests`** (5 tests) — covers spec criteria #21–23: pending order cancels successfully, unknown order returns `NotFound`, and non-pending orders (`Submitted`, `Completed`, `Cancelled`) return `InvalidStatus`.
- **Orders `SPEC.md`** updated with criteria #21–24 for order cancellation.

### Added (previous)
- **`SnackRack.Tests.UI` project** — new Playwright UI test project (`Microsoft.Playwright.Xunit 1.52`) targeting Chromium, with a `WebServerFixture` that spins up a real Kestrel server backed by a Testcontainers PostgreSQL instance so tests run fully in-process with no external server required.
- **`MenuPageTests`** (4 tests) — verifies the product table loads seeded rows, keyword search filters to matching products, the Clear link restores the full list, and each product row has an Order button.
- **`CreateOrderPageTests`** (5 tests) — verifies the product dropdown is populated, adding an item appears in the order table, adding the same item twice increments quantity to 2, adding two distinct items creates two rows, and the Submit button is visible.
- **`public partial class Program {}`** added to `Program.cs` so `WebApplicationFactory<Program>` can reference the entry point from the UI test project.

### Changed
- `Program.cs` auto-migration is now skipped when `IHostEnvironment` is `"Testing"`, letting test fixtures own the migration step and preventing double-migration when the dual Kestrel host is started.


- **`ProductSearchQuery`** (`Pages/Features/Products/ProductSearchQuery.cs`) — extracts all search logic (LIKE, semantic fallback, search log writing) from `Menu.OnGet` into a self-contained query object returning `ProductSearchResult`.
- **`AddItemToOrderCommand`** (`Pages/Features/Orders/AddItemToOrderCommand.cs`) — extracts `AddOrIncrement` and `GetProduct` helpers from `CreateModel` into a command object with `ExecuteAsync(orderId, productId, customer)`.
- **`SubmitOrderCommand`** (`Pages/Features/Orders/SubmitOrderCommand.cs`) — extracts order submission and customer-update logic from `CreateModel.OnPostSubmit` into a command object returning `SubmitOrderResult` with a `SubmitOutcome` discriminated by enum.
- **`AddItemToOrderCommandTests`** — 4 new integration tests covering new item, quantity increment, two distinct products, and unknown product ID.

### Changed
- `Menu` now injects `ProductSearchQuery` instead of `ApplicationDbContext` + `IEmbeddingService`; `OnGet` reduced to resolving userId, delegating to the query, and mapping the result to `TempData`/`ActiveProducts`.
- `CreateModel` now injects `AddItemToOrderCommand` and `SubmitOrderCommand`; `OnGet`, `OnPostAddItem`, and `OnPostSubmit` delegate all domain logic to commands.
- `Program.cs` registers `ProductSearchQuery`, `AddItemToOrderCommand`, and `SubmitOrderCommand` as scoped services.
- `MenuSearchTests` updated to construct `ProductSearchQuery` directly and assert on `ProductSearchResult.Products`.
- `SearchLogTests.BuildMenuPage` updated to construct `ProductSearchQuery` and pass it to the new `Menu` constructor.


- **Result pattern** — `Services/Result<T>` type with `IsSuccess`, `Value`, and `Error` properties, and `Success`/`Failure` factory methods for representing operation outcomes without exceptions.
- **`CLAUDE.md`** — added repo-root instructions file that Claude Code loads automatically every session, enforcing test runs after code changes, changelog updates, and summarising key conventions from `AGENTS.md`.
- **Product dropdown on Create Order page** — replaced free-text product name input with a `<select>` populated from active products (name + price). `AddItemToOrder` now carries `ProductId` (Guid) instead of `ProductName`; the AJAX handler resolves the product by ID.

### Changed
- `IEmbeddingService.GetEmbeddingAsync` return type changed from `Task<float[]>` to `Task<Result<float[]>>`.
- `OllamaEmbeddingService.GetEmbeddingAsync` now returns `Result.Failure` instead of throwing for null/whitespace input, non-2xx HTTP responses, and JSON deserialization errors. `ILogger<OllamaEmbeddingService>` added to constructor.
- `Menu.OnGet` semantic search fallback replaced try/catch with a `Result.IsSuccess` check — failures are handled explicitly without exceptions as control flow.
- `BackfillEmbeddings.OnPost` now handles embedding failures per-product (logging and skipping failures) rather than aborting the entire batch. Added `FailedCount` property and a `TempData["WarningMessage"]` when any items fail.

### Tests
- Updated `OllamaEmbeddingServiceTests` — constructor updated for new `ILogger` parameter; assertions updated to check `Result.IsSuccess` and `Result.Value`; tests that expected thrown exceptions now assert `Result.Failure` with the correct status code in the error message.
- Updated `MenuSearchTests` and `SearchLogTests` mock setups to return `Result<float[]>.Success(...)` to match the new interface return type.
- `SearchLogTests.OllamaUnavailable_WritesLog_WithTypeSemanticUnavailable` updated from `ThrowsAsync` to `ReturnsAsync(Result<float[]>.Failure(...))`.


## [0.6.0] — 2026-04-26

### Added
- **Search audit log** — every search on the Menu page writes a row to the new `search_logs` table recording the term, search path taken (`Like`, `Semantic`, `SemanticUnavailable`), result counts, top cosine distance, matched product IDs + distances (stored as `jsonb`), timestamp, and user ID if authenticated.
- **Search Logs admin page** at `/Features/Admin/SearchLogs` — paginated table of all search events with a "zero-result searches only" toggle for identifying gaps in product coverage or embedding quality.
- **Admin index page** at `/Features/Admin` — lists all admin sub-pages with descriptions so they are discoverable without knowing the URLs. Link added to the main nav bar.
- `AddSearchLogs` migration — creates the `search_logs` table with indexes on `SearchedAt` and `SearchType`.

### Changed
- **Graceful error handling** across all pages — errors are now surfaced to the user via a Bootstrap danger alert rendered globally in `_Layout.cshtml` using `TempData["ErrorMessage"]`.
  - `Menu.OnGet` — Ollama / semantic search failure degrades gracefully (friendly message, empty results) instead of returning a 500.
  - `BackfillEmbeddings.OnPost` — error stays on the backfill page with a message instead of silently redirecting to `/Index`. Replaced `Console.WriteLine` with `ILogger`.
  - `Orders/Create.OnPostSubmit` — `SingleAsync` replaced with `SingleOrDefaultAsync` + `NotFound()` guard; `SaveChangesAsync` wrapped in try/catch. `OnPostAddItem` returns `StatusCode(500)` JSON on DB failure.
  - `Reviews/Create.OnPostAsync` — null guard on `currentUser` returns `Forbid()` if the session expired between GET and POST; `SaveChangesAsync` wrapped in try/catch.
  - `Customers/Create.OnPostAsync` — `SaveChangesAsync` wrapped in try/catch.
- **Control flow** in `Menu.OnGet` refactored to use early returns — no `else` blocks, linear top-to-bottom reading.
- `AGENTS.md` and `CONTRIBUTING.md` updated with explicit **control flow** and **error handling** style guidelines.

### Tests
- `SearchLogTests` — 14 integration tests covering log writes for all three search paths, jsonb round-trip for `Results`, admin page ordering, `ZeroResultsOnly` filter, and `TotalCount` accuracy.
- `SearchLogModelTests` — 10 unit tests covering `SearchLog` defaults, `SearchResultItem` construction, and `SearchType` enum shape.

## [0.5.1] — 2026-04-25

### Added
- **Two-step product search** on the Menu page — LIKE search runs first; semantic search is used as a fallback only when LIKE returns no results.
  - Avoids calling Ollama for straightforward keyword queries.
  - Cosine distance threshold of `0.3` applied to semantic results to filter out low-relevance matches.
- **Logging** added to `Menu.OnGet()` to trace which search path was taken, embedding dimensions, per-product distance scores, and result counts.
- **Guard clause** in `OllamaEmbeddingService.GetEmbeddingAsync` — throws `ArgumentException` immediately on null or whitespace input before any HTTP call is made.

### Tests
- `MenuSearchTests` integration tests cover all four search scenarios: LIKE hit, semantic fallback, no results from either path, and empty search term.
- `OllamaEmbeddingServiceTests` — three new theory cases asserting `ArgumentException` is thrown for `null`, `""`, and `"   "` inputs.

## [0.5.0] — 2026-04-23

### Added
- **Semantic product search** powered by pgvector and Ollama (`nomic-embed-text`, 768 dims).
  - `IEmbeddingService` interface and `OllamaEmbeddingService` implementation (`Services/`).
  - `DescriptionEmbedding vector(768)` column on the `products` table.
  - HNSW index (`vector_cosine_ops`) for approximate nearest-neighbour queries.
  - Search form on the Menu page; results ordered by cosine distance when a query is present.
  - Admin backfill page at `/Features/Admin/BackfillEmbeddings` to generate embeddings for existing products.
  - Migration `AddVectorExtension` — installs the `vector` PostgreSQL extension, adds the column, and creates the index.
- **Docker Compose** (`docker-compose.yml`) to run the full stack (app, PostgreSQL with pgvector, Ollama).
  - `ollama-pull` one-shot service automatically pulls `nomic-embed-text` on first start.
  - `pgvector/pgvector:pg16` replaces plain `postgres:16` so the extension is available.
- `Ollama:BaseUrl` added to `appsettings.Development.json`.
- `Pgvector.EntityFrameworkCore` (v0.3.0) NuGet package.

## [0.4.0] — 2026-01-01

### Added
- `remove_hyphens` PostgreSQL function via migration `AddRemoveHyphensFunction`.
- Product search in the Orders page uses `remove_hyphens()` for hyphen-insensitive name matching.
- Additional product seed data (`AddNewProducts` migration).

## [0.3.0] — 2024-12-29

### Added
- **Reviews** feature — authenticated users can leave a title + comment per product.
  - `reviews` table with foreign keys to `products` and `AspNetUsers`.
  - `AllReviews` page with product-name search (`ILike`) and "only my reviews" filter.
  - `AddReviews` and `AddReviewsTitle` migrations.

## [0.2.0] — 2024-12-28

### Added
- **ASP.NET Core Identity** — scaffolded Login, Register, and Logout pages.
  - `ApplicationUser` extends `IdentityUser` with a `Reviews` navigation property.
  - `IdetityTables` migration creates the standard Identity schema.
- Registered users are linked to their `Customer` record via `UserId`.
  - `AddUserIdToCustomer` and `AddCustomerTypeToCustomers` migrations.
- `CustomerType` enum (`Guest`, `Registered`); authenticated checkout populates customer details from the Identity profile.

## [0.1.0] — 2024-12-20

### Added
- Initial project scaffolding — ASP.NET Core 10 Razor Pages with Npgsql / Entity Framework Core.
- `products`, `customers`, `orders`, and `order_items` tables (`CreateProducts` migration).
- Menu page listing active products.
- Order creation page with AJAX add-item handler and order status flow (`Pending → Submitted`).
- Guest checkout page captures name, email, and phone number.
- Order confirmation page.
- `OrderStatus` migration adds the status column.
- Product seed data (`SeedProducts` migration).
