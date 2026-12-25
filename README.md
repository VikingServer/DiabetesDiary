# DiabetesDiary

A personal diabetes diary backend built with ASP.NET Core, Entity Framework Core, and PostgreSQL. Track blood glucose, meals, carbohydrates, and insulin doses through a JWT-authenticated REST API.

The project is under active development. Swagger UI is the current interface; a frontend has not been implemented yet. Features described below reflect the current development state and may reach `main` after merging `develop`.

## Features

- Registration, JWT authentication, user profiles, and personal glucose target ranges.
- Blood glucose records with date filters and links to meals.
- Shared and personal food products, search, pagination, and archiving.
- Meals with product entries, manually entered carbohydrates, and recipe portions.
- Personal recipes with ingredient snapshots, editing, pagination, and archiving.
- Saved recipe portions with carbohydrate calculations and ingredient snapshots that preserve historical values.
- Insulin dose records, optional meal links, and a shared insulin catalog filtered by bolus or basal insulin.
- User ownership checks and integration tests backed by PostgreSQL containers.

HbA1c and change history currently have database models but no dedicated API. A frontend, CSV import, and application deployment in Docker remain planned.

## Project structure

| Project | Responsibility |
| --- | --- |
| `DiabetesDiary` | Web API, controllers, DTOs, validation, application services, and Swagger |
| `DiabetesDiary.Domain` | Entities, enums, and repository interfaces |
| `DiabetesDiary.Infrastructure` | EF Core configuration, repositories, and database migrations |
| `DiabetesDiary.IntegrationTests` | API, service, calculation, repository, and database tests |

## Run locally

Commands below use PowerShell and run from the repository root.

### Prerequisites

- .NET 9 SDK.
- A running PostgreSQL server and an account with access to the application database.
- EF Core CLI 9.x (`dotnet ef --version` to check).
- Docker for integration tests that use PostgreSQL containers.

If EF Core CLI is missing, install it:

```powershell
dotnet tool install --global dotnet-ef --version 9.0.7
```

### Configure local secrets

The API project already has a User Secrets ID. No additional `user-secrets init` is needed. The committed connection string and JWT signing key are empty.

Enter your PostgreSQL connection string:

```powershell
$dbConnection = Read-Host 'PostgreSQL connection string (Host=localhost;Database=diabetes_diary;Username=postgres;Password=...)'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' "$dbConnection" --project .\DiabetesDiary
Remove-Variable dbConnection
```

Generate and store a random JWT signing key:

```powershell
$jwtKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet user-secrets set 'Jwt:Key' "$jwtKey" --project .\DiabetesDiary
Remove-Variable jwtKey
```

User Secrets are stored outside the repository in your user profile. They are a local development configuration store, not an encrypted secrets manager. Replacing the JWT key invalidates previously issued tokens.

### Build and prepare the database

```powershell
dotnet restore .\DiabetesDiary.sln
dotnet build .\DiabetesDiary.sln --configuration Release --no-restore
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project .\DiabetesDiary.Infrastructure --startup-project .\DiabetesDiary
```

The environment setting lets EF Core load development User Secrets. Existing migrations are included in the repository; do not generate a new initial migration. EF Core can create the database if the PostgreSQL account has the required permissions. Otherwise, create it beforehand.

Migrations are not applied automatically on application startup. Review migrations and back up existing data before updating a database that contains records.

The insulin catalog is not populated automatically. An administrator must populate it before insulin doses can be recorded. Obtain actual IDs from `GET /api/insulin-types`; do not assume fixed IDs or a predefined set of entries.

### Start the API

```powershell
dotnet run --project .\DiabetesDiary --launch-profile http
```

Swagger UI: [http://localhost:5168/](http://localhost:5168/).

For HTTPS, use `--launch-profile https` and open [https://localhost:7013/](https://localhost:7013/). Trust the development certificate with `dotnet dev-certs https --trust` if needed.

Register using `POST /api/auth/register` or sign in using `POST /api/auth/login`. Copy the returned `token` into Swagger's **Authorize** dialog; enter the token itself for the HTTP Bearer scheme.

## API overview

All resource groups below require authentication. User-owned records are scoped to the current user.

| Resource | Base path | Operations |
| --- | --- | --- |
| Profile | `/api/users/me` | Read profile; update targets with `PUT /api/users/me/target-range` |
| Blood glucose | `/api/glucose-measurements` | Create, read, update, delete, and filter by date |
| Food products | `/api/food-products` | Create, read, update, search, paginate, and archive |
| Recipes | `/api/recipes` | Create, read, update composition, paginate, and archive |
| Meals | `/api/meals` | Create, read, update composition, delete, paginate, and filter by date |
| Insulin doses | `/api/insulin-doses` | Create, read, update, delete, and filter by date |
| Insulin catalog | `/api/insulin-types` | Read; optionally filter with `?kind=Bolus` or `?kind=Basal` |

See Swagger for request schemas and available query parameters. Validation errors use HTTP 400 with `application/problem+json`. Requests for another user's meal, recipe, or insulin dose return HTTP 404.

### Meals, recipes, and calculations

Meal entries use a `kind` discriminator: `Product`, `ManualCarbs`, or `RecipePortion`.

- Product entries calculate carbohydrates from weight and a saved carbohydrate value per 100 g.
- Manual entries store the supplied carbohydrate amount.
- Recipe portions copy the recipe's ingredient snapshots and use the portion weight and finished dish weight to calculate carbohydrates. A new portion can use the recipe's finished weight or an explicitly supplied value.
- Later edits to products or recipes do not automatically change saved meal snapshots.
- `PUT` uses an existing entry's `id` to update it. Entries without an ID are added; omitted existing entries are removed. Existing entries cannot switch kind or source product/recipe.
- Existing recipe portions recalculate changes to portion weight or finished dish weight using saved ingredient snapshots and the stored calculation version. Omit `finishedWeightGrams` to keep the saved output; explicit `null` is rejected. Corrections preserve ingredient snapshots and `snapshotCreatedAt`.
- Responses include `snapshotCreatedAt`; recipe portions also include `recipeId`, `finishedWeightGramsSnapshot`, and `recipeIngredients`.

Nutrition inputs use at most two decimal places. Product and portion carbohydrates are rounded to two decimal places using `MidpointRounding.AwayFromZero`. Meal carbohydrates are the sum of saved entry values. Bread units (XE) use **12 g of carbohydrates per unit**, rounded to two decimal places. Calculation version 1 is stored on each entry.

### Insulin records

Dose kinds are `Bolus`, `Correction`, and `Basal`. The selected insulin must exist in the catalog. Units range from 0.1 to 999.9, with at most one decimal place. An optional `mealId` must refer to the current user's meal; `null` removes the link during an update. This API records doses entered by the user; it does not calculate recommended insulin doses.

### Dates and UTC

Dates and date filters require an ISO 8601 timestamp with a time zone, for example `2026-11-01T12:30Z` or `2026-11-01T15:30+03:00`. Encode `+` as `%2B` in query strings.

Timestamps are normalized to UTC. Seconds and fractional seconds are truncated without rounding, and responses use minute precision: `2026-11-01T12:30Z`. Date filters include both boundaries. Invalid dates, missing required timestamps, and reversed date ranges are rejected.

## Tests

Start Docker, then run:

```powershell
dotnet test .\DiabetesDiary.IntegrationTests\IntegrationTests.csproj --configuration Release
```

Database tests use isolated PostgreSQL containers with the project's migrations and synthetic data. They do not depend on your local database or insulin catalog. GitHub Actions builds the solution and runs the test project for pull requests targeting `main`.

## Configuration outside Development

User Secrets are loaded automatically in Development. For other environments, provide `ConnectionStrings__DefaultConnection` and `Jwt__Key` through environment variables or your deployment platform's secret store. Keep the JWT issuer, audience, and expiry configuration consistent with the application settings. Never commit actual credentials or reuse test keys for a running deployment.
