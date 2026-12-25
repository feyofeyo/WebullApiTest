# WebullApiTest

Proyecto de prueba para la **Webull OpenAPI** desde C#. Webull no publica SDK para .NET (solo Python, Java,
Go y TypeScript), así que la firma de requests está implementada a mano en `WebullSigner`.

Este archivo es el contexto compartido del proyecto (viaja con git). Mantén al día la sección
"Decisiones" cuando se acuerde algo nuevo.

## Stack

- .NET 10, `HttpClient`, `Microsoft.Extensions.Configuration` (user-secrets + variables de entorno).
- **Pruebas:** xUnit.

## Estructura

```
src/
  WebullApiTest.Client     Firma (WebullSigner), cliente HTTP (WebullClient) y opciones.
  WebullApiTest.Console    Consola de pruebas contra la API.
tests/  WebullApiTest.Client.Tests
```

## Comandos

```bash
dotnet build WebullApiTest.sln
dotnet test WebullApiTest.sln
dotnet run --project src/WebullApiTest.Console
# Credenciales (sandbox / paperTrade, se piden en el Developer Console de Webull)
dotnet user-secrets set "Webull:AppKey" "<key>" --project src/WebullApiTest.Console
dotnet user-secrets set "Webull:AppSecret" "<secret>" --project src/WebullApiTest.Console
# Opcionales: "Webull:Host" (por defecto api.sandbox.webull.com; prod api.webull.com), "Webull:AccessToken" (2FA),
# "Webull:AccountId" (cuenta para el balance; por defecto la primera del listado), "Webull:TotalAssetCurrency" (p. ej. USD)
```

## Firma (resumen)

Ref: https://developer.webull.com/apis/docs/authentication/signature

1. Query + headers `x-app-key`, `x-timestamp` (`yyyy-MM-ddTHH:mm:ssZ` UTC), `x-signature-algorithm`
   (`HMAC-SHA256`), `x-signature-version` (`1.0`), `x-signature-nonce`, `host` → ordenados por nombre,
   `name=value` unidos con `&`.
2. `path & <pares> [& SHA256(body) en hex mayúsculas]`, todo URL-encoded.
3. `Base64(HMAC-SHA256(appSecret + "&", texto))` → header `x-signature`. Además `x-version: v3`.

El cuerpo de un POST debe ser JSON compacto y enviarse exactamente igual a como se firmó.

## Endpoints implementados

- `GetAccountListAsync` → `GET /trading/accounts/list`
- `GetAccountBalanceAsync` → `GET /trading/assets/balances/get?account_id=…[&total_asset_currency=…]`
  (parámetros tomados del SDK oficial de Python, `request/v2/get_account_balance_request.py`; la referencia
  web no los lista). Ojo: el SDK usa `HKD` por defecto en `total_asset_currency`; aquí solo se envía si se indica.
- `GetAccountPositionsAsync` → `GET /trading/assets/positions/list?account_id=…` (sin paginación; SDK
  `request/v2/get_account_positions_request.py`).
- `GetOpenOrdersAsync` → `GET /trading/orders/open-orders/list?account_id=…[&pagination_key=…]` (SDK nuevo
  `webull-inc/webull-openapi-python-sdk`, `webull/trade/request/v3/get_order_open_request_v2.py`; la versión
  con `page_size`/`last_client_order_id` está marcada como obsoleta).
- `GetOrderHistoryAsync` → `GET /trading/orders/historical-orders/list?account_id=…[&start_time=…][&end_time=…][&pagination_key=…]`
  (SDK nuevo, `OrderOperationV3.list_order_history`). Fechas en UTC con milisegundos y `Z` literal
  (`2026-12-18T15:46:21.400Z`); probado contra el sandbox, que rechaza `+0000`, `+00:00`, sin milisegundos,
  epoch y fecha sola (error 417 `OPENAPI_PARAM_ERR`).

Ojo: el repo `webull-inc/openapi-python-sdk` está archivado y usa rutas antiguas (`/openapi/...`, `/trade/...`);
la referencia vigente es `webull-inc/webull-openapi-python-sdk`.

## Decisiones

- Sin SDK oficial para C#: firma propia, validada con el ejemplo de la documentación (prueba unitaria).
- Por defecto se usa el sandbox; las credenciales de sandbox y producción no son intercambiables.
- Las credenciales nunca van en el repositorio: user-secrets o variables de entorno (`Webull__AppKey`).
