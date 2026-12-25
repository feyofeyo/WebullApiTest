# WebullApiTest

Proyecto de prueba para la **Webull OpenAPI** desde C#. Webull no publica SDK para .NET (solo Python, Java,
Go y TypeScript), así que la firma de requests está implementada a mano en `WebullSigner`.

**Objetivo:** averiguar si es viable un robot que compre acciones que cayeron y las venda al recuperarse (operaciones de
días a semanas), y construirlo solo si la estrategia gana dinero en simulación.

Este archivo es el contexto compartido del proyecto (viaja con git). Mantén al día la sección
"Decisiones" cuando se acuerde algo nuevo.

## Stack

- .NET 10, `HttpClient`, `Microsoft.Extensions.Configuration` (user-secrets + variables de entorno).
- SQL Server Express (`.\SQLEXPRESS01`, base `WebullApiTest`) con `Microsoft.Data.SqlClient`, sin ORM.
- **Pruebas:** xUnit.

## Estructura

```
src/
  WebullApiTest.Client     Firma (WebullSigner), cliente HTTP (WebullClient) y opciones.
  WebullApiTest.Data       Descarga de velas diarias (MarketDataDownloader) y su almacén en SQL Server (MarketDataStore).
  WebullApiTest.Console    Consola de pruebas contra la API y comando `descargar`.
tests/  WebullApiTest.Client.Tests, WebullApiTest.Data.Tests
```

## Comandos

```bash
dotnet build WebullApiTest.sln
dotnet test WebullApiTest.sln
dotnet run --project src/WebullApiTest.Console
# Descarga velas diarias a SQL Server (crea la base si no existe; se puede interrumpir y reanudar).
# Argumento opcional: valor de mercado mínimo en USD (300000000 por defecto)
dotnet run --project src/WebullApiTest.Console -- descargar
# Las pruebas de MarketDataStore se omiten si no se define un servidor (crean y borran bases temporales)
WEBULL_TEST_SQL='Server=.\SQLEXPRESS01;Integrated Security=true;TrustServerCertificate=true' dotnet test WebullApiTest.sln
# Credenciales (sandbox / paperTrade, se piden en el Developer Console de Webull)
dotnet user-secrets set "Webull:AppKey" "<key>" --project src/WebullApiTest.Console
dotnet user-secrets set "Webull:AppSecret" "<secret>" --project src/WebullApiTest.Console
# Opcionales: "Webull:Host" (por defecto api.sandbox.webull.com; prod api.webull.com), "Webull:AccessToken" (2FA),
# "Webull:AccountId" (cuenta para el balance; por defecto la primera del listado), "Webull:TotalAssetCurrency" (p. ej. USD),
# "ConnectionStrings:MarketData" (por defecto la base WebullApiTest en .\SQLEXPRESS01)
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

- `GetStockBarsAsync` → `POST /market-data/stocks/bars/list` (máx. 20 símbolos y 1200 velas; un símbolo inexistente
  hace fallar toda la petición con `INVALID_SYMBOL`). Historial: velas de minutos hasta 180 días, diarias hasta 1825.
- `GetMarketSectorsAsync` / `GetMarketSectorStocksAsync` → `GET /market-data/screeners/market-sectors/list` y `/get`.

Límites por endpoint: https://developer.webull.com/apis/docs/rate-limits (datos de mercado: 30/60 s en sandbox, 300/60 s en
producción). El sandbox da los datos de acciones con 15 min de retraso. La API no ofrece acciones deslistadas, así que
todo backtest con estos datos tiene sesgo de supervivencia.

Ojo: el repo `webull-inc/openapi-python-sdk` está archivado y usa rutas antiguas (`/openapi/...`, `/trade/...`);
la referencia vigente es `webull-inc/webull-openapi-python-sdk`.

## Decisiones

- Sin SDK oficial para C#: firma propia, validada con el ejemplo de la documentación (prueba unitaria).
- Por defecto se usa el sandbox; las credenciales de sandbox y producción no son intercambiables.
- Las credenciales nunca van en el repositorio: user-secrets o variables de entorno (`Webull__AppKey`).
- Solo acciones. Crypto se descartó: Webull cobra ~1% de spread por lado, más de lo que ganaba cualquier variante probada.
- Operaciones de días a semanas, no intradía. Configurable: % de caída, periodo, meta, stop y máximo de días.
- Riesgo (valores iniciales, configurables): 10% de la cuenta por acción, máximo 8 posiciones, máximo 2 por sector y
  ninguna posición abierta durante un reporte trimestral.
- Las velas se guardan ajustadas por splits y dividendos; al guardar, lo anterior al lote se reescala.
- Interfaz: Blazor Server, pero solo cuando haya una estrategia que gane. El robot será un servicio aparte de la pantalla.
- Backtests: ajustar solo con datos hasta 2024 y reservar 2025-2026 para el examen final; comparar siempre con entrar sin
  señal en las mismas fechas.
- Fases: 1 datos, 2 simulador, 3 búsqueda de estrategia (punto de decisión), 4 órdenes y riesgo en sandbox, 5 panel web,
  6 simulado en vivo, 7 dinero real.
- Resultado de la primera búsqueda (2026-12-25, 120 variantes): ninguna ventaja demostrada. Única pista: comprar lo que
  cae 10% más que su sector en 5 sesiones cuando SPY está bajo su media de 200 días (meta 10%, 20 sesiones, sin stop).
  2025-2026 ya se usó como examen; para validarla hacen falta 15-20 años de datos con empresas deslistadas.

## Plan de trabajo

- [x] **Fase 1. Datos:** velas diarias de Webull en SQL Server (comando `descargar`).
- [ ] **Fases 2 y 3. Simulador y búsqueda:** en curso. La primera búsqueda se hizo con código temporal, fuera del repo.
  - [ ] **Siguiente paso:** importador de los CSV de Sharadar Prices y prueba de la pista, desarrollados con su muestra
        gratuita de 30 empresas (https://sharadar.com/sample). Antes de ver datos completos, dejar escritos aquí la regla
        exacta y el resultado que cuenta como aprobado.
  - [ ] Cuando lo anterior funcione, contratar un mes de Sharadar Prices con historial completo (39 USD, lo decide el
        usuario), descargar y cancelar la renovación.
  - [ ] Correr la prueba una sola vez con 1998-2024. Si no aprueba, no se construye el robot con esta idea.
- [ ] **Fases 4 a 7:** órdenes y riesgo, panel web, simulado en vivo y dinero real. Solo si la fase 3 aprueba.

### Orden del siguiente paso

1. Revisar el formato de la muestra y comparar sus precios con los de Webull que ya están en la base.
2. Proponer la regla exacta y el criterio de aprobación, esperar el visto bueno del usuario y anotarlos aquí.
3. Programar el importador y el simulador, con sus pruebas.
4. Decir si ya conviene contratar el mes de Sharadar. No contratar ni pagar nada sin que el usuario lo decida.

### Cómo se hizo la primera búsqueda

Para que el simulador pueda reproducirla:

- **Acciones elegibles cada día:** precio de al menos 5 USD, volumen promedio de 20 sesiones de al menos 20 millones de USD
  diarios y 200 sesiones seguidas de datos (unas 1,600 acciones por día).
- **Señal:** rendimiento de 5 sesiones menos el promedio de las demás elegibles de su sector (mínimo 5 en el sector).
- **Entrada:** en la apertura de la sesión siguiente a la señal. **Costo:** 0.10% por operación completa.
- **Salida:** meta, stop o máximo de sesiones, lo que ocurra primero. Si meta y stop caen en la misma vela, cuenta el stop;
  si abre más allá de cualquiera de los dos, se sale al precio de apertura.
- **Comparación:** contra comprar cualquier elegible ese mismo día con la misma salida, y contra comprar y mantener SPY.
- **Cartera:** límites de riesgo de "Decisiones"; si sobran señales, primero la que más cayó contra su sector.
- **Periodos:** ajuste 2023-2024 (la media de 200 días consume 2022) y examen 2025-2026.
- **Sin probar:** el filtro de reportes trimestrales (se usó el volumen inusual como sustituto).

Licencia de Sharadar (https://sharadar.com/terms): uso personal; con plan mensual hay que borrar los datos en los 30 días
siguientes al fin de la suscripción (los resultados se conservan). No subir los datos al repo ni enviar tablas completas a
servicios de IA.
