# Segunda búsqueda de estrategia

**Estado (2026-12-25): terminada. La variante elegida no aprobó el examen.** Variantes, periodos y criterio se aprobaron antes de correrla.

## Periodos

- **Búsqueda:** 1999 a 2012. Incluye las caídas de 2000-2002 y 2008. Aquí se comparan las 12 variantes.
- **Examen:** 2013 a 2022. Incluye las caídas de 2018, 2020 y 2022. Lo presenta una sola variante, una sola vez.
- **Aparte, no decide:** 2023 a 2026, porque ya se probó ahí una versión de Impulso con datos de Webull.

De 2013 a 2022 ya conocemos a SPY y los resultados de la Estrategia 1, pero ninguna de estas ideas se ha probado ahí.

## Ideas: 3 familias, 4 variantes cada una

En las tres, SPY se compara con su media y, si cierra debajo, el dinero queda en efectivo sin intereses. Señales al cierre y
operaciones en la apertura siguiente.

| Familia | Regla | Variantes |
|---|---|---|
| A. Tendencia de SPY | Tener SPY solo mientras cierre sobre su media | Media de 100 o 200 sesiones; revisión semanal o mensual |
| B. Rotación de sectores | Los ETF de sector que más subieron (XLB, XLE, XLF, XLI, XLK, XLP, XLU, XLV, XLY) | Alza de 6 o 12 meses; 2 o 3 ETF |
| C. Impulso en acciones | Las acciones que más subieron, sin contar el último mes | Alza de 6 o 12 meses; 10 o 20 acciones |

- B y C se revisan cada mes, usan la media de 200 sesiones y reparten el dinero en partes iguales.
- C usa las acciones elegibles de la Estrategia 1 (5 USD, 20 millones de USD diarios), con un máximo de 20% de las posiciones
  por sector y 30% menos si una acción sale de bolsa sin que la compren.
- Costo por operación completa: 0.10%, y también 0.30%.

## Quién pasa al examen

La variante con mayor ganancia anual dividida entre su mayor caída, con costo de 0.30%, siempre que en la búsqueda:

1. gane más que comprar y mantener SPY;
2. al menos 3 de las 4 variantes de su familia también le ganen a SPY, para no elegir una casualidad.

Si ninguna cumple, no hay examen y la búsqueda termina.

## Criterio del examen (con costo de 0.30%, deben cumplirse todos)

1. Gana más que comprar y mantener SPY.
2. Su mayor caída no supera la de SPY.
3. Gana más que SPY también al quitar su mejor año.
4. En B y C: supera al 95% de 1,000 carteras al azar con las mismas fechas, cantidad de posiciones y límites. En A no aplica.

## Cambios frente a las decisiones actuales

- A y B operan ETF, no acciones individuales.
- C usa 10 o 20 posiciones; hoy el límite es de 8 posiciones con 10% cada una.
- Las posiciones pueden durar meses, no solo de días a semanas.
- No se compran caídas: es lo contrario de la idea original, que ya no aprobó.

## Detalles fijados antes de correrla

- **Revisiones:** al cierre de la última sesión de la semana o del mes; se opera en la apertura siguiente. El filtro de SPY también se
  mira solo en las revisiones. "6 o 12 meses" son 126 o 252 sesiones y "el último mes", 21.
- **Reparto:** en cada revisión mensual se vuelve a partes iguales. El costo se cobra por mitades, al comprar y al vender, sobre lo operado.
  Si hay menos candidatas que lugares, lo que sobra queda en efectivo.
- **Comienzo:** cada variante empieza en la primera revisión de 1999 o después en que tiene los datos necesarios, y se compara con SPY
  desde esa misma fecha. Los ETF de sector existen desde diciembre de 1998, así que B empieza a mediados o a fines de 1999.
- **Salidas de bolsa:** al último precio, con 30% menos si no la compraron; el dinero espera en efectivo hasta la siguiente revisión.
  Una acción suspendida se conserva hasta que vuelva a cotizar.
- **Punto 3 del examen:** se quita, a la variante y a SPY, el año en que la variante le sacó más diferencia.
- **Examen:** empieza en la revisión del 2012-12-31, para contar 2013 completo. Las carteras al azar invierten solo en los meses en que la
  variante lo hace, con la misma cantidad de ETF.

## Resultado de la búsqueda (2026-12-25)

Con costo de 0.30%, hasta 2012-12-31 (comando `buscar`). La caída de SPY fue de -55.2%.

| Variante | Desde | Total | SPY | Mayor caída | Anual / caída |
|---|---|---|---|---|---|
| A. Media de 100, semanal | 1999-01-08 | 14% | 43% | -46.5% | 0.02 |
| A. Media de 100, mensual | 1999-01-29 | 65% | 43% | -30.9% | 0.12 |
| A. Media de 200, semanal | 1999-01-08 | 17% | 43% | -33.0% | 0.03 |
| A. Media de 200, mensual | 1999-01-29 | 149% | 43% | -17.3% | 0.39 |
| B. 2 ETF, 6 meses | 1999-06-30 | 180% | 32% | -22.0% | 0.36 |
| **B. 3 ETF, 6 meses** | 1999-06-30 | 183% | 32% | -17.6% | **0.46** |
| B. 2 ETF, 12 meses | 1999-12-31 | 148% | 23% | -20.8% | 0.35 |
| B. 3 ETF, 12 meses | 1999-12-31 | 131% | 23% | -20.8% | 0.32 |
| C. 10 acciones, 6 meses | 1999-01-29 | 259% | 43% | -69.5% | 0.14 |
| C. 20 acciones, 6 meses | 1999-01-29 | 316% | 43% | -65.5% | 0.16 |
| C. 10 acciones, 12 meses | 1999-01-29 | 424% | 43% | -65.8% | 0.19 |
| C. 20 acciones, 12 meses | 1999-01-29 | 382% | 43% | -57.7% | 0.21 |

Pasa al examen **B. 3 ETF, alza de 6 meses**. La familia A queda fuera: solo 2 de sus 4 variantes ganaron más que SPY.

## Resultado del examen (2026-12-25): NO APRUEBA

Del 2012-12-31 al 2022-12-30, con costo de 0.30% (comando `examinar`):

| | Total | Anual | Mayor caída |
|---|---|---|---|
| Comprar y mantener SPY | 223.6% | 12.5% | -33.7% |
| B. 3 ETF, alza de 6 meses | 94.6% | 6.9% | -23.3% |

- Punto 1, no: gana menos de la mitad que SPY. Punto 2, sí. Punto 3, no: 120.6% contra 295.4%.
- Punto 4, no: el percentil 95 de las carteras al azar fue 105.8% (mediana de 60.6%).
- Aparte, 2023 a 2026: 13.5% contra 103.6% de SPY, y peor que la mediana al azar (30.4%).
- El cálculo de la búsqueda se verificó con una implementación independiente (183.5% y -17.6%).
- 2013-2022 ya se usó como examen. Presentar ahí otra variante de esta lista sería elegir después de ver el resultado.
