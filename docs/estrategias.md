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

### Variante solo con empresas líderes (2026-12-25): NO APRUEBA

Todas las reglas de la Estrategia 1 (caída contra las elegibles de su sector, meta de 10%, 20 sesiones, sin stop), pero solo compra
líderes: las 50 acciones más operadas en dólares en las 252 sesiones previas, recalculadas al inicio de cada mes. El 50 se fijó antes de
ver resultados; 10 y 100 se informan como contraste. Sin el filtro reproduce el resultado original. Se le da seguimiento en simulado desde el 2026-12-24 (`docs/seguimiento.md`).

De 1998-10-15 a 2022-11-30, con el resto en SPY:

| | Operaciones | Total, costo 0.10% | Total, costo 0.30% | Mayor caída (0.10%) | Ventaja sobre cualquier líder (límite inferior) |
|---|---|---|---|---|---|
| Comprar y mantener SPY | | 493% | | -55.2% | |
| **50 líderes** | 651 | 773% | 668% | -56.6% | 0.31 (-0.42) |
| 10 líderes | 222 | 486% | 460% | -58.6% | 1.21 (0.31) |
| 100 líderes | 952 | 464% | 367% | -69.8% | -0.01 (-0.66) |

50 líderes por periodo, con costo de 0.10%:

| | Estrategia + SPY | SPY | Operaciones |
|---|---|---|---|
| 1998-2012 | 132% | 73% | 468 |
| 2013 a 2022-11 | 267% | 235% | 183 |
| 2022-12 a 2024 (aparte) | 49.8% | 48.6% | 9 |
| 2025-2026 (aparte) | 46.9% | 29.5% | 45 |

- Con 50 líderes no cumple el punto 1 (ventaja no demostrada) ni el 4 (con costo de 0.30%, caída de -57.9%, 2.7 puntos más que SPY).
  Los puntos 1 a 3 se midieron contra comprar cualquier líder el mismo día, no cualquier elegible.
- Sola, sin SPY: 133% contra 493%. Media de 1.56% por operación, 68% ganadoras, la peor -84.6%. Entre las señales: Lehman (-99%),
  Fannie Mae (-92%), Bear Stearns (-85%) y AIG (-84%), todas líderes en 2008.
- **Resultado frágil.** Se excluyeron SCMR, LVLT, STRZA, HSAC1 y CHZS por volumen erróneo o sospechoso, después de ver la primera corrida.
  Con ellas el total era 426%, menos que SPY. Quitando también toda empresa con algún split inverso: 599%, y tampoco aprueba.
- Gana a SPY en los cuatro periodos, pero todos estos años ya se habían usado. Solo se puede confirmar con datos futuros.

**Análisis de las 709 operaciones con 50 líderes, 1998-10 a 2026-12** (con SPY: 1,804% contra 1,038%)

- Casi toda la diferencia con SPY viene de 2008 (-14% contra -37%), 2020 (31% contra 18%) y 2026 (21% contra 10%).
- El 59% llega a la meta. El 17% pierde más de 10% y se come dos tercios de lo que ganan esas.
- Las 33 que perdieron más de 30%: 27 son de 2000-2002, 2008-2009 y 2022, y en 28 SPY también bajó o quedó igual. Un año después solo 7
  valían más que al comprarlas.

### Pista: comprar solo con SPY muy por debajo de su media (2026-12-25): NO CONFIRMADA

Salió de revisar seis características de esas 709 operaciones: con SPY más de 5.8% bajo su media de 200 la media fue 3.7%; con SPY más cerca,
-0.3%. Se probó con el mismo corte en las elegibles que no son líderes. No es una prueba independiente: son los mismos años.

| No líderes, todas las señales | SPY más de 5.8% abajo | SPY más cerca | Diferencia (IC 90%) |
|---|---|---|---|
| 1998-2026 | 2.54% | 0.47% | 2.07 (-0.03 a 4.21) |
| 1998-2012 | 0.88% | -0.55% | 1.43 (-0.74 a 3.61) |
| 2013-2026 | 5.78% | 1.51% | 4.26 (1.81 a 6.56) |

- Condiciones fijadas antes: mejor en ambos periodos (sí), diferencia distinguible de la suerte (no, por muy poco) y ventaja sobre comprar
  cualquier no líder el mismo día (sí: 0.61, de 0.26 a 0.93).
- Cuenta de no líderes + SPY con el filtro: 1,672% contra 1,038% de SPY, pero con caída de -72%. En 1998-2012 el filtro no ayudó a la cuenta:
  101%, contra 115% comprando solo con SPY cerca de su media.
- Líderes con el filtro: 2,381% y caída de -50%, contra 1,804% y -57% sin él. No demuestra nada: de ahí salió la idea.

### Otras metas y caídas con 50 líderes (2026-12-25): se mantiene 10% y 10%

Se probaron 40 combinaciones en 1998-2026, años ya usados: orientan, no eligen. Con el resto en SPY (SPY: 1,038%), costo de 0.10%.

| Meta (con caída de 10%) | Ganadoras | Pérdida media | Media por operación | Total | Mayor caída |
|---|---|---|---|---|---|
| 2% | 90% | -20.0% | -0.01% | 658% | -67% |
| 3% | 87% | -19.4% | 0.25% | 857% | -62% |
| 5% | 80% | -16.6% | 0.75% | 1,109% | -63% |
| 7% | 74% | -16.5% | 1.02% | 1,282% | -59% |
| **10%** | 68% | -15.0% | 1.71% | 1,804% | -57% |
| 15% | 60% | -14.9% | 1.37% | 1,180% | -60% |
| 20% | 57% | -15.1% | 1.79% | 1,387% | -59% |
| Sin meta | 52% | -14.6% | 1.58% | 992% | -63% |

| Caída contra su sector (con meta de 10%) | Operaciones | Media por operación | Total | Mayor caída |
|---|---|---|---|---|
| 5% | 1,077 | 0.91% | 1,216% | -64% |
| 7% | 932 | 0.77% | 1,031% | -59% |
| **10%** | 709 | 1.71% | 1,804% | -57% |
| 15% | 379 | 1.82% | 1,605% | -51% |
| 20% | 212 | 1.67% | 1,182% | -60% |

- Metas de 2% y 3%: más aciertos, pero menos ganancia que con 10% en todas las caídas probadas y también en las no líderes.
- La mejor combinación fue caída de 15% con meta de 20% (2,145%, 319 operaciones). Es la mejor de 40, así que no se adopta.

## Rebote en una acción líder, intradía (2026-12-25): descartada

Comprar una empresa líder cuando cae 2% contra el cierre anterior sin que caiga el mercado, y venderla al recuperarse. Primero con
Google (GOOGL) y después con las líderes. Reglas fijadas antes de ver resultados; el código fue temporal y no se conservó. "Neta" es
el promedio por operación con costo de 0.10%; "ventaja" es contra comprar sin señal.

**1. Velas de 5 minutos de Webull** (2026-06-29 a 2026-12-24, 126 sesiones). SPY no baja más de 0.5% en ese momento; compra en la
vela siguiente; vende al volver al cierre anterior o, si no llega, al cierre del día. Una operación diaria por acción.

| | Operaciones | Neta | Ganadoras | Llegó a la meta |
|---|---|---|---|---|
| GOOGL | 15 | -0.08% | 53% | 0% |
| 12 líderes | 210 | -0.14% | 45% | 8% |

- Líderes: GOOGL, AAPL, MSFT, AMZN, NVDA, META, TSLA, AVGO, JPM, LLY, WMT y V. La peor operación, -10.6% (NVDA, 2026-11-20).
- Otras 7 variantes (caída de 1.5% o 3%, sin filtro de SPY o con SPY en positivo, meta de 1% o de media recuperación, salida solo al
  cierre): en las líderes la mejor queda en 0.00% neta, y ninguna se distingue de cero.

**2. Velas diarias de Sharadar.** GOOGL desde 2004; líderes desde 1999: las 10 acciones más operadas del año anterior.

| | Operaciones | Neta | Ventaja (puntos, IC 90%) |
|---|---|---|---|
| GOOGL, orden límite a -2%, vende el mismo día | 1,003 | -0.11% | 0.00 (-0.07 a 0.07) |
| Líderes, igual | 19,523 | -0.13% | 0.10 (0.04 a 0.16) |
| Líderes, orden límite a -4% | 7,299 | 0.00% | 0.34 (0.24 a 0.44) |
| GOOGL, señal al cierre, hasta 5 sesiones | 122 | 0.02% | -0.24 (-0.71 a 0.21) |
| Líderes, igual | 2,667 | -0.26% | 0.08 (-0.20 a 0.34) |

- La orden límite no filtra por SPY: con velas diarias no se sabe cómo iba SPY a esa hora. La señal al cierre sí exige SPY >= -0.5%.
- La orden límite supera a comprar en la apertura en las líderes, pero no cubre el costo.
- GOOGL con SPY bajo su media de 200 dio 1.23% neta (30 operaciones), pero es un subgrupo entre muchos y las líderes no lo confirman
  (-0.28%, 895 operaciones).
- Sin probar: el filtro de reportes trimestrales. Ya se usaron todos los años disponibles.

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
