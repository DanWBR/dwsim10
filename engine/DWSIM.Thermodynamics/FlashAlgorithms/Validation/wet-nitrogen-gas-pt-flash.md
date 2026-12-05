# Vapour-liquid PT flash of a wet nitrogen-rich gas (dwsim11 discussion #173)

## Case

The feed is a natural gas that has 55.1 % nitrogen, 30.8 % methane and 0.44 % water in mole fractions. The
other compounds are ethane, propane, the butanes, isopentane, oxygen, CO2 and H2S. The flash runs at
30.65 bar with Peng-Robinson and the default interaction parameters. The water dew point of the gas is near
48.6 C, so below that temperature the gas should split into vapour and a liquid that is almost pure water.

## What went wrong

From the Raoult K values, the first liquid of the nested-loops flash holds water and the heavier hydrocarbons
together. Below 40 C the loop drifted toward a hydrocarbon-rich liquid (17.6 % water at 35 C), and then that
liquid vanished. The flash reported all vapour, but on its own K values the vapour was below its dew point
(sum(z/K) = 2.27 at 35 C). The stability check after the loop didn't catch it, because it tested an
all-vapour result only when the K values were near 1. The inside-out flash starts from the same estimates
and failed in the same way.

## Change

`NestedLoops.PTStabilityCheck` now also tests an all-vapour result whose dew-point sum on its own K values
(`EOSDewSum`) is above 1. The stability test then finds the water-rich phase, and the flash splits the feed
from it.

## Results

The vapour fraction is in mole fractions. VLLE is the three-phase flash, which already found the liquid.

| T (C) | VLE before | VLE after | Inside-out before | Inside-out after | VLLE |
|---|---|---|---|---|---|
| 25 | | 0.996686 | | | 0.996686 |
| 30 | 1 | 0.997057 | | | 0.997058 |
| 35 | 1 | 0.997535 | 1 | 0.997535 | 0.997536 |
| 40 | 0.998144 | 0.998144 | | | 0.998144 |
| 42.6 | 0.998522 | 0.998522 | | | 0.998522 |

At 35 C, the liquid has 99.98 % water after the change. The independent Peng-Robinson calculation in the
discussion (Python `thermo`, every kij = 0) gives a vapour fraction of about 0.9978. The small difference
comes from the interaction parameters of the DWSIM database.

Before the change, the nested loops v2 flash and the Gibbs minimization flash in the current code already gave
0.997535 at 35 C.

The test `WetNitrogenGasPTFlashTests` in `tests/DWSIM.Engine.SmokeTests` checks the vapour-liquid flash
against the three-phase one at 25, 30, 35 and 40 C, and the inside-out flash at 35 C.
