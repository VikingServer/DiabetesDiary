# DiabetesDiary

Backend дневника диабета на ASP.NET Core (.NET 9), Entity Framework Core и PostgreSQL.
Реализованы регистрация и вход через JWT, профиль пользователя, целевой диапазон
глюкозы и CRUD замеров с фильтрацией по датам, каталог продуктов, приёмы пищи с расчётом ХЕ,
личные рецепты и учёт доз инсулина. Для HbA1c и истории изменений пока подготовлены
модели и таблицы. Клиентского интерфейса нет.

## Структура

- `DiabetesDiary` — Web API, контроллеры, DTO, сервисы и Swagger.
- `DiabetesDiary.Domain` — сущности, перечисления и интерфейсы репозиториев.
- `DiabetesDiary.Infrastructure` — EF Core, PostgreSQL, репозитории и миграции.

## Требования

- .NET SDK 9.0.
- Запущенный PostgreSQL и учётная запись с доступом к базе `diabetes_diary`.
- EF Core CLI 9.x. Например, установка версии 9.0.7:

```powershell
dotnet tool install --global dotnet-ef --version 9.0.7
```

Если инструмент уже установлен, проверьте версию командой `dotnet ef --version`.
Все команды ниже выполняются из корня решения.

## Локальная конфигурация

Пароль БД и ключ подписи JWT не хранятся в исходниках. Для Development используются
.NET User Secrets: идентификатор уже задан в проекте API, выполнять `user-secrets init` не нужно.
User Secrets хранятся в профиле пользователя вне проекта; это локальное хранилище,
не зашифрованный менеджер секретов.

Настройте строку подключения (подставьте свои параметры). Следующая команда
запрашивает строку целиком, не сохраняя её значение в истории команд PowerShell:

```powershell
$dbConnection = Read-Host 'Строка подключения PostgreSQL (Host=localhost;Database=diabetes_diary;Username=postgres;Password=...)'
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' "$dbConnection" --project .\DiabetesDiary
Remove-Variable dbConnection
```

Создайте случайный JWT-ключ длиной 32 байта и сохраните его:

```powershell
$jwtKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet user-secrets set 'Jwt:Key' "$jwtKey" --project .\DiabetesDiary
Remove-Variable jwtKey
```

Если локальные секреты уже перенесены из прежнего `appsettings.json`, повторять
настройку не требуется. При смене JWT-ключа ранее выданные токены перестанут проходить проверку.

В `appsettings.json` остаются только несекретные настройки JWT: issuer, audience
и время действия токена. Строка подключения и ключ оставлены пустыми и должны
поступать из внешней конфигурации.

## Восстановление пакетов и применение миграций

```powershell
dotnet restore .\DiabetesDiary.sln
dotnet build .\DiabetesDiary.sln --no-restore
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project .\DiabetesDiary.Infrastructure --startup-project .\DiabetesDiary
```

Переменная окружения нужна EF CLI для загрузки User Secrets. Команда применяет
все имеющиеся миграции, включая `InitialCreate` и `AddIdentity`; заново создавать
их при первом запуске не нужно. Если базы нет, EF может создать её при наличии
соответствующих прав у учётной записи PostgreSQL. Иначе создайте базу заранее.

При изменении модели добавьте новую миграцию и проверьте её перед применением:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef migrations add DescribeYourChange --project .\DiabetesDiary.Infrastructure --startup-project .\DiabetesDiary
dotnet ef database update --project .\DiabetesDiary.Infrastructure --startup-project .\DiabetesDiary
```

Миграции хранятся в `DiabetesDiary.Infrastructure/Migrations` и включаются в Git.
Приложение не применяет их автоматически при запуске. Перед обновлением базы
с важными данными сделайте резервную копию.

## Запуск

```powershell
dotnet run --project .\DiabetesDiary --launch-profile http
```

Swagger: <http://localhost:5168/>. Профиль запуска устанавливает окружение Development.
Для HTTPS используйте профиль `https`: <https://localhost:7013/>. При необходимости
доверьте локальный сертификат командой `dotnet dev-certs https --trust`.

В Swagger зарегистрируйтесь через `POST /api/auth/register` или войдите через
`POST /api/auth/login`. Скопируйте поле `token` в диалог **Authorize**
(для схемы HTTP Bearer — сам токен). После этого доступны `/api/users/me`
и `/api/glucose-measurements`, `/api/food-products`, `/api/meals`, `/api/recipes`,
`/api/insulin-doses` и `/api/insulin-types`.

## Даты и UTC

`dateTime` замера и фильтры `from` / `to` принимают дату и время ISO 8601
с обязательным часовым поясом: `2026-10-23T14:30Z` или `2026-10-23T17:30+03:00`.
В query string знак `+` кодируйте как `%2B`.
API переводит время в UTC и сохраняет с точностью до минуты. Секунды и доли секунд
во входных данных допустимы для совместимости, но отбрасываются без округления.
Ответы содержат дату, часы и минуты без секунд: `2026-10-23T14:30Z`.
Фильтры включают обе границы и также имеют точность до минуты.
Отсутствующая дата замера, дата без времени или часового пояса, некорректная дата
и период с `from` позже `to` возвращают HTTP 400 с `application/problem+json`.
Пропущенные фильтры не ограничивают период; переданные пустые значения считаются ошибкой.

## Конфигурация вне Development

User Secrets автоматически загружаются только в Development. При развёртывании
задайте `ConnectionStrings__DefaultConnection` и `Jwt__Key` через переменные
окружения или менеджер секретов платформы. Двойное подчёркивание обозначает
вложенную секцию конфигурации .NET. Не добавляйте значения секретов в Git.

## Учёт доз инсулина

Все запросы требуют JWT. Доступ к дозам и связанным приёмам пищи ограничен текущим пользователем.

- `GET /api/insulin-types` — чтение общего справочника типов (`id`, `name`, `kind`).
- `POST /api/insulin-doses` — создать запись; возвращает 201 и Location.
- `GET /api/insulin-doses?from=2026-11-01T00:00Z&to=2026-11-30T23:59Z` — список собственных записей, от новых к старым. Обе границы включены, фильтры необязательны.
- `GET /api/insulin-doses/{id}` — получить запись.
- `PUT /api/insulin-doses/{id}` — полностью заменить поля записи; возвращает 200.
- `DELETE /api/insulin-doses/{id}` — удалить запись; возвращает 204.

Тело POST и PUT (значения иллюстрируют формат API):

```json
{
  "insulinTypeId": 1,
  "doseKind": "Bolus",
  "units": 2.5,
  "dateTime": "2026-11-16T12:30+03:00",
  "mealId": null
}
```

`insulinTypeId` должен существовать в справочнике. Справочник пока не наполняется автоматически;
API предоставляет только его чтение. На пустой базе создание доз потребует предварительного
наполнения справочника администратором. Этот этап не добавляет и не изменяет данные рабочей БД.

`doseKind`: `Bolus`, `Correction`, `Basal`. `units` — от 0.1 до 999.9 включительно,
не более одного знака после запятой (точность существующего поля БД).
Дата обязательна, принимает часовой пояс, сохраняется в UTC с точностью до минуты.
Необязательный `mealId` должен указывать на собственный приём пищи; `null` убирает связь при PUT.
Ответ содержит `id` и поля тела запроса, дата возвращается в UTC.
Чужие и отсутствующие дозы возвращают 404. Ошибки данных, неизвестный тип инсулина,
чужой или отсутствующий приём пищи и некорректный период возвращают 400 с `application/problem+json`.
