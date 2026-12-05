# Equilibrium reactor: solving from the previous solution (dwsim11#171)

**The problem:** with `UsePreviousSolution` on, the reactor R-1 of the Mars ISRU propellant plant (Case Library,
`cases/clean-energy/mars-isru-propellant-plant`, outlet-temperature mode, internal tolerance 1e-10) didn't return.
From the previous extents, the Newton solver of the extents ended at a point where the sum of squared errors stayed at
1.0. The reactor's loop then repeated the same solve up to `InternalLoopMaximumIterations` (1000) times, and each solve
went through all 36 damping and perturbation combinations of the solver, for each of the four penalty schemes.

**The fix:**
- The reactor's loop stops when three passes in a row don't lower the error by 0.1 %, and the pass counts as failed.
- When a solve that started from the previous solution fails, the reactor solves again from the default estimates
  before it tries the other penalty schemes. A dynamic run keeps its previous extents.

## Results (2026-12-05)

Each reactor was solved alone while its inlet mass flow went 1.0, then 0.70 to 1.30 and back to 0.70 times the saved
flow in steps of 0.05 (26 solves), once with `UsePreviousSolution` on and once from a cold start. "Old" is master
df99e57b, "new" is the same code with the fix. The outlet mole fractions of the new code are equal to those of the old
code to 6 decimals at every point that the old code solved.

| Flowsheet | Reactor | Old, previous solution | New, previous solution | Old, cold | New, cold |
|---|---|---|---|---|---|
| Tutorial 06 - Reaction Systems | first Equilibrium reactor | 26/26, 0.07 s | 26/26, 0.07 s | 26/26, 0.08 s | 26/26, 0.08 s |
| Tutorial 09 - Ammonia Synthesis | first Equilibrium reactor | 26/26, 0.06 s | 26/26, 0.06 s | 26/26, 0.08 s | 26/26, 0.09 s |
| Tutorial 13 - Methanol Synthesis | first Equilibrium reactor | 26/26, 0.06 s | 26/26, 0.06 s | 26/26, 0.08 s | 26/26, 0.08 s |
| tests/flowsheets/SO2OxidationEquilibrium | first Equilibrium reactor | 26/26, 0.32 s | 26/26, 0.26 s | 26/26, 0.85 s | 26/26, 0.70 s |
| tests/flowsheets/GibbsAndEquilibriumReactors | first Equilibrium reactor | 26/26, 0.84 s | 26/26, 1.23 s | 26/26, 1.39 s | 26/26, 1.53 s |
| Mars ISRU propellant plant | R-1 | 1/26, the second solve (0.70) didn't return within 60 s | 26/26, 0.52 s | 26/26, 0.55 s | 26/26, 0.60 s |

The times are the sum of the 26 solves.

## How to reproduce

A console program that references `engine/DWSIM.FluentAPI` loads the flowsheet with `Flowsheet.Load`, solves it, sets
`UsePreviousSolution` on the reactor, and then, for each flow factor, sets the inlet stream's mass flow, calculates the
inlet stream and calls `Solve()` on the reactor alone, with a 60 s limit. For the cold start it clears
`PreviousReactionExtents` before each solve. `DWSIM_NEWTON_DAMP_TRACE=1` prints each Newton iteration, which shows the
stall at a sum of squares of 1.0.
