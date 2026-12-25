# Seguimiento en simulado: Estrategia 1 con las 50 líderes

**Estado (2026-12-25):** en marcha desde el cierre del 2026-12-24. No envía órdenes ni usa dinero, ni siquiera en el sandbox.

Los años de 1998 a 2026 ya se usaron para buscar y examinar, así que esta variante solo se puede confirmar con sesiones nuevas.
Antecedentes en `docs/estrategias.md`.

## Uso

```bash
dotnet run -c Release --project src/WebullApiTest.Console -- seguir                 # descarga, guarda las señales e informa
dotnet run -c Release --project src/WebullApiTest.Console -- seguir sin-descargar   # solo con lo ya descargado
```

Correrlo después de las 16:30 de Nueva York, cada día o al menos una vez por semana. Si se salta días, la siguiente vez se pone al
corriente. Necesita las credenciales de Webull, no los datos de Sharadar.

## Regla congelada

- Las reglas de la Estrategia 1, sin cambios: SPY bajo su media de 200 sesiones, caída de 10% o más contra su sector en 5 sesiones, compra en
  la apertura siguiente, meta de 10%, máximo 20 sesiones, sin stop, 10% por acción, 8 posiciones y 2 por sector.
- Solo compra las 50 acciones con más dinero operado en las 252 sesiones previas, elegidas al empezar cada mes. GOOG no cuenta: ya está GOOGL.
- El dinero sin usar está en SPY. Costo de 0.10% por operación, y también se informa con 0.30%.
- Cambiar la regla, la fecha de inicio o los grupos de sectores obliga a empezar de nuevo.

## Criterio (propuesto, falta que el usuario lo apruebe)

Se revisa una sola vez, al llegar a 100 operaciones cerradas, y deben cumplirse los cuatro puntos de la Estrategia 1. La ventaja se mide contra
comprar cualquier líder el mismo día. En el pasado hubo unas 27 operaciones por año, muy concentradas en los mercados débiles: puede tardar
unos 4 años. Con 100 operaciones, una ventaja pequeña todavía puede no distinguirse de la suerte.

## Cómo funciona

- Las señales de cada sesión se guardan una sola vez (`PaperSessions`, `PaperSignals`) y no cambian aunque después se corrijan las velas.
- Las compras y ventas se recalculan con esas señales y el simulador del backtest, para que los splits y dividendos no las descuadren.
- Si menos del 95% de las acciones de la sesión anterior tiene vela, la descarga se da por incompleta y la sesión no se guarda.
- Los sectores de Webull se agrupan en los 11 de Sharadar (`WebullSectors`), con algunas empresas grandes corregidas a mano.

## Comprobaciones (2026-12-25)

- Con Sharadar, el código reproduce la prueba de 1998-2022: 651 operaciones y 773.4%.
- Solo con datos de Webull, 2025-2026 da 45.7%, contra 46.9% con Sharadar; 45 operaciones en ambos.

## Límites

- Webull no dice por qué una acción deja de cotizar. Se supone una pérdida de 30% y sale un aviso; si la compraron o cambió de símbolo, hay que
  corregirlo a mano.
- Compra al precio de apertura de la vela diaria. Una orden real puede salir algo peor.
- No evita los reportes trimestrales, igual que en las pruebas.
