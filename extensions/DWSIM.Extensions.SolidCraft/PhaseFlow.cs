using System;
using DWSIM.Interfaces;

namespace DWSIM.Extensions.SolidCraft
{
    /// <summary>
    /// What a line carries, phase by phase: the share of the pipe section each phase takes (the
    /// in-situ fraction, or holdup) and the velocity it moves at. The gas slips past the liquid
    /// by the Chisholm (1972) slip ratio; the solids move with the liquid when there is one and
    /// with the gas otherwise, and the two liquids move together.
    /// </summary>
    public struct PhaseFlow
    {
        /// <summary>In-situ fractions of the pipe section: gas, the lighter liquid, the heavier liquid and the solids (they add up to 1 when anything flows).</summary>
        public double Gas, Liquid, HeavyLiquid, Solid;

        /// <summary>Velocities of the gas, of the liquids and of the solids, m/s.</summary>
        public double GasVelocity, LiquidVelocity, SolidVelocity;

        public bool Flows => Gas + Liquid + HeavyLiquid + Solid > 0;

        /// <summary>The phases the line carries, as "vapor + liquid + solid".</summary>
        public string Description
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>();
                if (Gas > 0) parts.Add("vapor");
                if (Liquid > 0 && HeavyLiquid > 0) parts.Add("two liquids");
                else if (Liquid > 0 || HeavyLiquid > 0) parts.Add("liquid");
                if (Solid > 0) parts.Add("solid");
                return string.Join(" + ", parts);
            }
        }

        /// <summary>The phase flow of a stream in a pipe of the given inside diameter, mm.</summary>
        public static PhaseFlow Of(IMaterialStream ms, double insideDiameter)
        {
            var result = new PhaseFlow();
            var area = Math.PI * Math.Pow(insideDiameter / 1000, 2) / 4;
            if (ms == null || !(area > 0)) return result;

            Phase(ms, 2, out var qg, out var mg);
            Phase(ms, 3, out var q1, out var m1);
            Phase(ms, 4, out var q2, out var m2);
            Phase(ms, 7, out var qs, out var msol);
            if (qg + q1 + q2 + qs <= 0) return result;

            // the heavier liquid goes to the bottom of a horizontal line
            var light = q1;
            var heavy = q2;
            if (q1 > 0 && q2 > 0 && m1 / q1 > m2 / q2)
            {
                light = q2;
                heavy = q1;
            }

            // the liquids and the solids they carry make one stream that the gas slips past; with
            // no liquid, the solids ride on the gas
            var ql = q1 + q2;
            var ml = m1 + m2;
            bool solidsInLiquid = ql > 0;
            var qc = ql + (solidsInLiquid ? qs : 0);
            var mc = ml + (solidsInLiquid ? msol : 0);
            var qgc = qg + (solidsInLiquid ? 0 : qs);
            var mgc = mg + (solidsInLiquid ? 0 : msol);

            double voidFraction;
            if (qc <= 0) voidFraction = 1;
            else if (qgc <= 0) voidFraction = 0;
            else
            {
                var rhoG = mgc / qgc;
                var rhoL = mc / qc;
                var x = mgc / (mgc + mc);
                var slip = Math.Max(1, Math.Sqrt(Math.Max(0, 1 - x * (1 - rhoL / rhoG))));
                voidFraction = 1 / (1 + slip * (1 - x) / x * rhoG / rhoL);
                if (double.IsNaN(voidFraction)) voidFraction = qgc / (qgc + qc);
            }

            var vg = voidFraction > 0 ? qgc / (area * voidFraction) : 0;
            var vl = voidFraction < 1 ? qc / (area * (1 - voidFraction)) : 0;
            result.GasVelocity = qg > 0 ? vg : 0;
            result.LiquidVelocity = ql > 0 ? vl : 0;
            result.SolidVelocity = qs > 0 ? (solidsInLiquid ? vl : vg) : 0;

            var liquidSection = 1 - voidFraction;
            if (solidsInLiquid)
            {
                result.Gas = voidFraction;
                result.Liquid = liquidSection * light / qc;
                result.HeavyLiquid = liquidSection * heavy / qc;
                result.Solid = liquidSection * qs / qc;
            }
            else
            {
                result.Gas = qgc > 0 ? voidFraction * qg / qgc : 0;
                result.Solid = qgc > 0 ? voidFraction * qs / qgc : 0;
            }
            // a single liquid is the light one
            if (result.Liquid <= 0 && result.HeavyLiquid > 0)
            {
                result.Liquid = result.HeavyLiquid;
                result.HeavyLiquid = 0;
            }
            return result;
        }

        static void Phase(IMaterialStream ms, int index, out double q, out double m)
        {
            q = 0;
            m = 0;
            if (!ms.Phases.TryGetValue(index, out var p) || p == null) return;
            m = Finite(p.Properties.massflow.GetValueOrDefault());
            if (!(m > 0))
            {
                m = 0;
                return;
            }
            q = Finite(p.Properties.volumetric_flow.GetValueOrDefault());
            if (!(q > 0))
            {
                var rho = Finite(p.Properties.density.GetValueOrDefault());
                q = rho > 0 ? m / rho : 0;
            }
            if (!(q > 0)) m = 0;
        }

        static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;
    }
}
