# Equilibrium reactor: the default internal tolerance (dwsim11#170)

**The change:** a new Equilibrium reactor starts with `InternalLoopTolerance` = 1e-7 (it was 1e-3).
`ExternalLoopTolerance` stays at 0.01. A saved file keeps the tolerances it was saved with, so the results of existing
files don't change.

## Results (2026-12-05)

Each reactor was solved alone while its inlet mass flow went 1.0, then 0.70 to 1.30 and back to 0.70 times the saved
flow in steps of 0.05 (26 solves), once with `UsePreviousSolution` on and once from a cold start. The reference is the
same sweep at an internal tolerance of 1e-12. The table gives the largest and the median difference in any outlet mole
fraction from the reference, and the sum of the 26 solve times.

| Flowsheet | Start | 1e-3 / 0.01 (old default) | 1e-7 / 0.01 (new default) | 1e-7 / 1e-7 | Reference time |
|---|---|---|---|---|---|
| Tutorial 06 - Reaction Systems | previous | 1.1e-3 (median 7.6e-4), 0.10 s | 1.0e-5 (1.0e-5), 0.08 s | 1.0e-5 (1.0e-5), 0.09 s | 0.08 s |
| Tutorial 06 - Reaction Systems | cold | 6.8e-4 (6.8e-4), 0.08 s | 1.0e-5 (1.0e-5), 0.08 s | 1.0e-5 (1.0e-5), 0.08 s | 0.08 s |
| Tutorial 09 - Ammonia Synthesis | previous | 2.6e-3 (2.6e-3), 0.06 s | 5.2e-7 (3.2e-7), 0.06 s | 5.2e-7 (3.2e-7), 0.08 s | 0.07 s |
| Tutorial 09 - Ammonia Synthesis | cold | 6.6e-4 (6.6e-4), 0.08 s | 5.5e-7 (2.1e-7), 0.08 s | 5.5e-7 (2.1e-7), 0.09 s | 0.08 s |
| Tutorial 13 - Methanol Synthesis | previous | 1.6e-3 (1.5e-3), 0.06 s | 4.4e-6 (3.6e-6), 0.05 s | 4.4e-6 (3.6e-6), 0.06 s | 0.06 s |
| Tutorial 13 - Methanol Synthesis | cold | 1.6e-3 (1.6e-3), 0.08 s | 4.4e-6 (3.5e-6), 0.09 s | 4.4e-6 (3.5e-6), 0.09 s | 0.08 s |
| tests/flowsheets/SO2OxidationEquilibrium | previous | 2.4e-3 (1.1e-3), 0.28 s | 2.2e-5 (5.3e-6), 0.29 s | 2.2e-5 (5.3e-6), 0.29 s | 0.28 s |
| tests/flowsheets/SO2OxidationEquilibrium | cold | 1.1e-3 (1.1e-3), 0.66 s | 8.9e-6 (8.9e-6), 0.76 s | 8.9e-6 (8.9e-6), 0.60 s | 0.59 s |
| tests/flowsheets/GibbsAndEquilibriumReactors | previous | 4.7e-4 (2.6e-5), 0.55 s | 4.4e-6 (3.6e-6), 0.64 s | 4.4e-6 (3.6e-6), 1.60 s | 2.37 s |
| tests/flowsheets/GibbsAndEquilibriumReactors | cold | 9.5e-5 (9.5e-5), 2.02 s | 3.4e-6 (3.4e-6), 1.24 s | 3.4e-6 (3.4e-6), 1.10 s | 1.14 s |

All 26 points solved in every run. The internal tolerance accounts for the whole difference: at 1e-7 the outlet is 30 to
5000 times closer to the reference than at 1e-3, at about the same time. Tightening the external tolerance as well
doesn't move the outlet, and the external tolerance is also the limit of the reactor's check for negative mole
fractions, so it stays at 0.01.

## How to reproduce

The same console program as in `equilibrium-previous-solution.md` sets the reactor's tolerances from the environment
variables `EQ_TOLIN` and `EQ_TOLEX` and solves the flowsheet once before the sweep. The test
`ANewReactorHasTheTightToleranceAndASavedOneKeepsItsOwn` in `tests/DWSIM.Engine.SmokeTests/EquilibriumReactorTests.cs`
checks the new default and that a saved value survives a save and a load.
