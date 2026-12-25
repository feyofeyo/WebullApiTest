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
  WebullApiTest.Data       Descarga de velas diarias (MarketDataDownloader) y su almacén en SQL Server (MarketDataStore);
                           importador de los CSV de Sharadar (SharadarCsv, SharadarStore).
  WebullApiTest.Backtest   Simulador sin acceso a red: regla (ReboundStrategy), cuenta (Portfolio), criterio (Evaluation);
                           rotación entre valores (Rotation), segunda búsqueda (RotationSearch) y su examen (RotationExam);
                           seguimiento en simulado (PaperTracking) y grupos de sectores de Webull (WebullSectors).
  WebullApiTest.Console    Consola de pruebas contra la API y comandos `descargar`, `importar-sharadar`, `simular`, `buscar` y `examinar`.
tests/  WebullApiTest.Client.Tests, WebullApiTest.Data.Tests, WebullApiTest.Backtest.Tests
```

## Comandos

```bash
dotnet build WebullApiTest.sln
dotnet test WebullApiTest.sln
dotnet run --project src/WebullApiTest.Console
# Descarga velas diarias a SQL Server (crea la base si no existe; se puede interrumpir y reanudar).
# Argumento opcional: valor de mercado mínimo en USD (300000000 por defecto)
dotnet run --project src/WebullApiTest.Console -- descargar
# Importa los archivos stocks*, funds*, tickers* y actions* (.csv o .zip) de Sharadar; reemplaza lo que hubiera
dotnet run -c Release --project src/WebullApiTest.Console -- importar-sharadar <carpeta>
# Estrategia 1 con el criterio aprobado. "webull" usa las velas de Webull (años ya vistos) y sirve para comprobar el simulador
dotnet run -c Release --project src/WebullApiTest.Console -- simular sharadar
dotnet run -c Release --project src/WebullApiTest.Console -- simular webull
# Segunda búsqueda (docs/busqueda-2.md): 12 variantes en 1999-2012 y examen de la elegida
dotnet run -c Release --project src/WebullApiTest.Console -- buscar
dotnet run -c Release --project src/WebullApiTest.Console -- examinar
# Seguimiento en simulado de la Estrategia 1 con las 50 líderes (docs/seguimiento.md); "seguir sin-descargar" no usa la red
dotnet run -c Release --project src/WebullApiTest.Console -- seguir
# Las pruebas de MarketDataStore, SharadarStore, PaperStore y PaperTracking se omiten si no se define un servidor (crean y borran bases temporales)
WEBULL_TEST_SQL='Server=.\SQLEXPRESS01;Integrated Security=true;TrustServerCertificate=true' dotnet test WebullApiTest.sln
# Credenciales (sandbox / paperTrade, se piden en el Developer Console de Webull)
dotnet user-secrets set "Webull:AppKey" "<key>" --project src/WebullApiTest.Console
dotnet user-secrets set "Webull:AppSecret" "<secret>" --project src/WebullApiTest.Console
# Opcionales: "Webull:Host" (por defecto api.sandbox.webull.com; prod api.webull.com), "Webull:AccessToken" (2FA),
# "Webull:AccountId" (cuenta para el balance; por defecto la primera del listado), "Webull:TotalAssetCurrency" (p. ej. USD),
# "ConnectionStrings:MarketData" (por defecto la base WebullApiTest en .\SQLEXPRESS01),
# "ConnectionStrings:Sharadar" (por defecto la base WebullApiTestSharadar)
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
  Acepta `end_time` (epoch en milisegundos) para paginar hacia atrás; probado con `M5`.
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
- La pista se llama **Estrategia 1: Rebote en mercado débil**. Reglas, resultados e ideas descartadas en `docs/estrategias.md`;
  revisarlo antes de probar otra idea y anotar ahí cada una, también las que fallen.
- Regla y criterio de la Estrategia 1 aprobados por el usuario el 2026-12-25. Decide 1998 a noviembre de 2022; de diciembre de
  2022 a 2024 se informa aparte. No cambiar la regla ni el criterio después de ver los datos completos.
- Resultado de la prueba (2026-12-25): la Estrategia 1 **no aprueba** (ventaja de 0.25 puntos, caída de -68% contra -55% de SPY).
  No se construye el robot con esta idea. 1998-2024 ya se usó como examen de esta regla.
- La Estrategia 1 con stop (10% o 20%) o hasta 60 sesiones tampoco pasó en 1998-2012; el stop empeora el resultado.
- Costos de Webull en EE. UU. (https://www.webull.com/pricing, 2026-12-25): sin comisión en acciones y ETF; SEC 0.00206% del monto al
  vender y CAT 0.000003 USD por acción. El 0.10% de las simulaciones es casi todo margen para la diferencia entre compra y venta.
- Segunda búsqueda (tendencia de SPY, rotación de ETF de sector e impulso en acciones): la elegida, 3 ETF con alza de 6 meses, ganó
  183% contra 32% de SPY en 1999-2012, pero 95% contra 224% en el examen de 2013-2022. No se construye el robot con ella.
- Rebote intradía en Google y en empresas líderes (caída de 2%, 2026-12-25): **descartado**; no cubre el costo ni en velas de 5 minutos
  ni en 1999-2026. Detalle en `docs/estrategias.md`.
- Estrategia 1 solo con las 50 acciones más operadas (2026-12-25): **no aprueba**. Ganó 773% contra 493% de SPY en 1998-2022, pero la ventaja no
  está demostrada y depende de excluir 5 acciones con volumen erróneo. Solo datos futuros pueden confirmarla. Detalle en `docs/estrategias.md`.
- Seguimiento en simulado de esa variante desde el 2026-12-24, pedido por el usuario (`docs/seguimiento.md`). Regla congelada: no cambiarla ni
  sacar conclusiones antes de 100 operaciones cerradas. No envía órdenes y solo usa datos de Webull.
- Pista sin confirmar (2026-12-25): la Estrategia 1 rinde más cuando SPY está más de 5.8% bajo su media de 200. No cambia la regla del
  seguimiento. Detalle en `docs/estrategias.md`.
- Los backtests con datos de Webull engañan: no incluyen las empresas que quebraron. Usar Sharadar.
- Los datos de Sharadar van en una base propia (`WebullApiTestSharadar`): al terminar la licencia basta con borrarla.

## Plan de trabajo

- [x] **Fase 1. Datos:** velas diarias de Webull en SQL Server (comando `descargar`).
- [ ] **Fases 2 y 3. Simulador y búsqueda:** en curso. La primera búsqueda se hizo con código temporal, fuera del repo.
  - [x] Importador de los CSV de Sharadar Prices y prueba de la pista, desarrollados con su muestra
        gratuita de 30 empresas (https://sharadar.com/sample). Antes de ver datos completos, dejar escritos aquí la regla
        exacta y el resultado que cuenta como aprobado.
  - [x] Contratar un mes de Sharadar Prices con historial completo e importarlo (45.8 millones de velas, 9 minutos).
  - [x] Correr la prueba una sola vez (`simular sharadar`): **no aprueba**.
  - [x] Segunda búsqueda, con 12 variantes en 1999-2012 y examen en 2013-2022 (`docs/busqueda-2.md`): **no aprueba**.
  - [x] Variantes de la Estrategia 1: intradía, 50 líderes, metas y caídas. Ninguna aprueba; la de 50 líderes pasa a seguimiento simulado.
  - [ ] **Siguiente paso:** correr el seguimiento (`seguir`). Borrar los datos de Sharadar (base
        `WebullApiTestSharadar` y `datos/sharadar`) en los 30 días siguientes al fin de la suscripción.
- [ ] **Fases 4 a 7:** órdenes y riesgo, panel web, simulado en vivo y dinero real. Solo si la fase 3 aprueba.

### Pendientes (2026-12-25)

- [ ] **Usuario:** cancelar la renovación de Sharadar (plan Prices mensual, contratado el 2026-12-25), si no lo ha hecho.
- [x] **Usuario:** cambiar la clave de Sharadar (hecho el 2026-12-25).
- [ ] **Usuario:** correr `seguir` al menos cada semana, después de las 16:30 de Nueva York.
- [ ] **Usuario:** aprobar el criterio del seguimiento (revisar una sola vez, a las 100 operaciones cerradas).
- [ ] **Usuario:** decidir si se agrega al seguimiento la cuenta B: misma regla, pero solo compra con SPY más de 5.8% bajo su media de 200.
- [ ] Tarea de Windows que corra `seguir` de lunes a viernes a las 17:00 de Nueva York y avise de compras, ventas o errores. El usuario pidió
      **no crearla todavía**.
- [ ] Nueva línea: estrategia con **opciones**, que el usuario verá en otro chat. Falta revisar qué datos históricos de opciones hay; los de
      Sharadar Prices no las incluyen. La decisión "Solo acciones" se tomó para la Estrategia 1.
- [ ] Borrar los datos de Sharadar cuando el usuario lo pida, a más tardar 30 días después del fin de la suscripción: la base
      `WebullApiTestSharadar` y la carpeta `datos/sharadar`. Los resultados se conservan y el seguimiento no los necesita.

Estado: ninguna estrategia ha aprobado y no se recomienda usar dinero real. La Estrategia 1 con las 50 líderes está en seguimiento simulado
desde el 2026-12-24, sin operaciones todavía (`docs/seguimiento.md`). Metas y caídas distintas de 10% ya se probaron y no se adoptan.
Si surge otra idea con acciones, revisar antes `docs/estrategias.md` y `docs/busqueda-2.md`: todos los años de 1998 a 2026 ya se usaron.

### Orden del siguiente paso

1. Revisar el formato de la muestra y comparar sus precios con los de Webull que ya están en la base. **Hecho** (ver
   "Formato de Sharadar").
2. Proponer la regla exacta y el criterio de aprobación, esperar el visto bueno del usuario y anotarlos aquí. **Hecho**
   (`docs/estrategias.md`).
3. Programar el importador y el simulador, con sus pruebas. **Hecho.** `simular webull` reproduce el cálculo previo (107
   operaciones, 90.8% sola, 192.4% con SPY).
4. Decir si ya conviene contratar el mes de Sharadar. No contratar ni pagar nada sin que el usuario lo decida.

### Formato de Sharadar

Revisado el 2026-12-25 con la muestra (clave pública `test-api-key`, `https://api.sharadar.com/v1.0/data/<tabla>?format=csv`,
máximo 10,000 filas por petición, `skip` para paginar). Docs: https://sharadar.com/docs/stocks

- `stocks` y `funds` (SPY está en `funds`): `ticker,date,open,high,low,close,volume,closeadj,closeunadj,lastupdated`.
- OHLC y volumen van ajustados solo por splits. Para ajustar también por dividendos y spinoffs, multiplicar OHLC por
  `closeadj / close` (el volumen no). El mínimo de 5 USD debe usar `closeunadj`, el precio real de ese día.
- El volumen de algunas acciones está mal ajustado por splits inversos: LVLT sale unas 15 veces por encima y SCMR también está inflado.
  C y AIG están bien. Revisarlo antes de ordenar por dinero operado.
- `tickers`: 21,107 valores en `table=stocks`, 14,840 deslistados. `sector` tiene 11 valores e `industry` unos 145; son los
  actuales, no los históricos. `category` permite descartar las preferentes.
- `actions` trae el motivo de salida: `acquisitionby`, `mergerto`, `bankruptcyliquidation`, `regulatorydelisting`,
  `voluntarydelisting`, `delisted`. Los reportes trimestrales (`events`) no vienen en el plan Prices.
- Comparación con Webull (30 empresas y SPY, 1,200 sesiones): diferencia mediana del cierre 0.01%. Los errores vistos son de
  Webull: KO sin ajustar del 2023-06-15 al 2023-09-13 (saltos falsos de ~11%), HON sin el spinoff de 2025-10-30 y con el
  volumen mal ajustado (x4) antes de su split inverso de 2026. La primera búsqueda se hizo con esos datos.
- Descarga completa: `https://api.sharadar.com/v1.0/data/<tabla>?api_key=<clave>&years=full` (redirige a un .zip; `stocks` pesa
  ~950 MB). Estimado a partir de una importación de 3.8 millones de velas (36 s, 390 MB): menos de 10 minutos y ~5 GB.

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
