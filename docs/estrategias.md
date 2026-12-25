# Estrategias

Fichas de las estrategias analizadas. Resultados con las velas de Webull de la base local, que tienen sesgo de supervivencia
(sin deslistadas) y algunos errores de ajuste. Son los mismos años usados para buscar ideas: orientan, no demuestran nada.

Cuenta simulada en todas: 10% por acción, máximo 8 posiciones y 2 por sector, costo de 0.10% por operación completa. El
efectivo no gana intereses; "+ SPY" significa que el dinero sin usar está invertido en SPY (sin costo por moverlo).
Se usaron los 11 sectores de Sharadar (`tickers.sector`).

## Estrategia 1: Rebote en mercado débil

**Estado (2026-12-25):** **descartada.** No aprobó la prueba con los datos desde 1998.

Compra acciones que cayeron mucho más que su sector cuando el mercado está débil, y las vende al rebotar.

- **Mercado:** SPY cierra bajo su media de 200 sesiones. Si no, no hay compras; las posiciones abiertas siguen su curso.
- **Elegibles:** precio de al menos 5 USD, volumen promedio de 20 sesiones de al menos 20 millones de USD diarios y 200
  sesiones seguidas de datos.
- **Señal, al cierre:** rendimiento de 5 sesiones menos el promedio de las demás elegibles de su sector, de -10% o peor
  (mínimo 5 empresas más en el sector).
- **Orden:** primero la que más cayó contra su sector.
- **Entrada:** en la apertura siguiente, con 10% del valor de la cuenta al cierre anterior.
- **Salida:** meta de 10% (o la apertura, si abre más arriba); si no, al cierre de la sesión 20, contando la de compra. Sin stop.

Resultados del 2022-12-29 al 2026-12-24 (1,000 sesiones, 91 con mercado débil):

| | Total | Anual | Mayor caída | 2023 | 2024 | 2025 | 2026 |
|---|---|---|---|---|---|---|---|
| Comprar y mantener SPY | 103.1% | 19.4% | -18.8% | 26.2% | 24.9% | 17.7% | 9.8% |
| Estrategia 1 sola | 90.8% | 17.6% | -10.2% | 27.6% | 0.0% | 23.6% | 19.8% |
| Estrategia 1 + SPY | 192.4% | 30.9% | -14.9% | 39.7% | 24.9% | 38.4% | 20.7% |
| SPY en las mismas fechas y montos | 32.4% | 7.3% | -11.2% | 15.4% | 0.0% | 4.6% | 9.2% |

- 107 operaciones, media de 6.40%, 81% ganadoras, la peor -35.4%; 9% del dinero invertido en promedio.
- Con costo de 0.30%: 86.9% en total. Con los ~60 sectores de Webull: 62.2% sola y 149.5% con SPY.
- 200 carteras de elegibles al azar en las mismas fechas: mediana de 30.7%, percentil 95 de 44.6%.

### Prueba con Sharadar (aprobada el 2026-12-25, antes de ver los datos completos)

- Precio mínimo con `closeunadj`. Acciones deslistadas: salida al último precio, con 30% menos si no fue por compra o fusión.
- Periodo que decide: 1998 a noviembre de 2022. De diciembre de 2022 a 2024, informado aparte.
- Aprueba si cumple todo:
  1. Ventaja sobre comprar cualquier elegible el mismo día de al menos 0.5 puntos por operación, promediando por mes, con el
     límite inferior del intervalo de confianza del 90% sobre cero.
  2. Sigue positiva al quitar el mejor año.
  3. Sigue positiva con costo de 0.30%.
  4. Con el resto en SPY gana más que comprar y mantener SPY, con costo de 0.10% y también de 0.30%, y su caída máxima no
     supera a la de SPY por más de 2 puntos porcentuales.

Detalles fijados al programarla (`Evaluation`, comando `simular sharadar`):

- El intervalo se calcula remuestreando 10,000 veces los meses con señales en bloques de 3 consecutivos.
- Punto 3: la señal paga 0.30% y la base 0.10%, así que resta 0.2 puntos a la ventaja.
- Punto 4: el costo de 0.30% y la tolerancia de 2 puntos los aprobó el usuario después, también antes de ver los datos completos.
- Las acciones suspendidas no se pueden vender hasta que vuelven a cotizar.

### Resultado (2026-12-25): NO APRUEBA

Del 1998-10-15 al 2022-11-30: 1,661 sesiones de mercado débil, 109 meses con señales, 13,265 acciones cargadas (con deslistadas).

| | Total | Anual | Mayor caída |
|---|---|---|---|
| Comprar y mantener SPY | 493.0% | 7.7% | -55.2% |
| Estrategia 1 sola | 83.9% | 2.6% | -62.0% |
| Estrategia 1 + SPY | 667.9% | 8.8% | -68.1% |
| Estrategia 1 + SPY, costo de 0.30% | 480.9% | 7.6% | -71.2% |

- Punto 1, no: ventaja de 0.25 puntos (se pedían 0.5), límite inferior -0.02.
- Punto 2, sí: 0.21 sin el mejor año. Punto 3, sí: 0.05.
- Punto 4, no: con costo de 0.30% gana menos que SPY, y la caída es 13 a 16 puntos mayor.
- 1,392 operaciones, media de 0.89%, 69% ganadoras, la peor -93.8%.
- Aparte, 2022-12 a 2024 tampoco cumple ningún punto: ventaja de -0.46 y 48.3% contra 48.6% de SPY. Con Webull ese periodo
  parecía bueno porque no trae las empresas que quebraron (Silicon Valley Bank y Signature cayeron más de 99%).
- Diagnóstico posterior, no decide: sin el descuento del 30% por salir de bolsa el resultado es el mismo. Ventaja de 0.08 en
  1998-2012 y de 0.65 en 2013-2022, pero también en ese tramo la caída fue mucho mayor que la de SPY (-51.9% contra -33.7%).

### Variantes con stop y más tiempo (2026-12-25): descartadas

Probadas solo con 1998-2012, con el resto en SPY (SPY: 73%, caída de -55%). Ninguna cumplió el criterio. El código no se conservó.

| Stop | 20 sesiones | 40 sesiones | 60 sesiones |
|---|---|---|---|
| Sin stop | 91% (caída -68%) | 61% (-75%) | 242% (-62%) |
| 10% | -49% (-87%) | -43% (-87%) | -32% (-84%) |
| 20% | 22% (-75%) | 28% (-70%) | 36% (-69%) |

- El stop evita las pérdidas de más de 50%, pero vende antes del rebote y las pérdidas pequeñas suman más.
- 60 sesiones sin stop: ventaja de 0.29 puntos (límite inferior -0.21) y más caída que SPY. Con 40 pierde contra SPY: parece casualidad.

## Ideas para mercado fuerte (SPY sobre su media de 200): descartadas

Probadas el 2026-12-25 con parámetros típicos fijados de antemano, una sola variante de cada una. Salida a las 20 sesiones.
Del 2023-03-17 al 2026-12-24, porque piden un año de datos previos:

| | Total | Mayor caída | Junto con la 1 |
|---|---|---|---|
| Comprar y mantener SPY | 98.9% | -18.8% | |
| Estrategia 1 + SPY | 155.9% | -14.9% | |
| Impulso + SPY | 118.4% | -47.5% | 36.6% |
| Caída en tendencia + SPY | -1.7% | -42.3% | 23.9% |
| Ruptura + SPY | 73.8% | -43.7% | 107.4% |

- **Impulso:** las de mayor alza en 12 meses sin contar el último. Según el día de inicio, el total va de 85% a 190%.
- **Caída en tendencia:** la señal y la meta de la Estrategia 1, en acciones sobre su propia media de 200. Peor que el azar.
- **Ruptura:** máximo de 252 sesiones con el doble de su volumen promedio de 20 sesiones.
- Todas empeoran a la Estrategia 1, en parte porque llegan al mercado débil ocupando sus lugares.
