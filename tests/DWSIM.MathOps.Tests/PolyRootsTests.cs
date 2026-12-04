//    Poly_Roots from the closed forms: the roots the three Newton starts of CalcRoots found, and nothing that is not a root.
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.MathOps.MathEx;
using NUnit.Framework;

namespace DWSIM.MathOps.Tests
{
    [TestFixture]
    public class PolyRootsTests
    {
        /// <summary>Peng-Robinson's cubic in Z for a pure compound (omega 0.152) at reduced temperature and pressure.</summary>
        static double[] Cubic(double Tr, double Pr)
        {
            double w = 0.152, k = 0.37464 + 1.54226 * w - 0.26992 * w * w;
            double alpha = Math.Pow(1 + k * (1 - Math.Sqrt(Tr)), 2);
            double A = 0.45724 * alpha * Pr / (Tr * Tr), B = 0.07780 * Pr / Tr;
            // Coeff(0) the constant term through Coeff(3) the z^3 term
            return new[] { -(A * B - B * B - B * B * B), A - 3 * B * B - 2 * B, -(1 - B), 1.0 };
        }

        static double Residual(double[] c, double z) =>
            Math.Abs(((c[3] * z + c[2]) * z + c[1]) * z + c[0]) / (Math.Abs(c[3] * z * z * z) + Math.Abs(c[2] * z * z) + Math.Abs(c[1] * z) + Math.Abs(c[0]));

        /// <summary>
        /// Over a grid of 60 x 60 states (Tr 0.3-2, Pr 1e-6-10): every root a converged Newton start of CalcRoots found is
        /// among Poly_Roots' roots, every Poly_Roots root satisfies the cubic, and the smallest and the largest - the
        /// liquid and the vapour root the cubic models take - are the ones CalcRoots gave.
        /// </summary>
        [Test]
        public void TheClosedFormsGiveTheRootsTheNewtonStartsFound()
        {
            int cubics = 0, compared = 0;
            for (int i = 0; i < 60; i++)
                for (int j = 0; j < 60; j++)
                {
                    double Tr = 0.3 + 1.7 * i / 59.0, Pr = Math.Pow(10, -6 + 7.0 * j / 59.0);
                    var c = Cubic(Tr, Pr);
                    var poly = PolySolve.Poly_Roots(c);
                    var newRoots = Enumerable.Range(0, 3).Select(r => poly[r, 0]).ToList();
                    Assert.That(Enumerable.Range(0, 3).All(r => poly[r, 1] == 0.0), Is.True);
                    foreach (var z in newRoots) Assert.That(Residual(c, z), Is.LessThan(1e-12), $"Tr {Tr}, Pr {Pr}, z {z}");
                    var old = PolySolve.CalcRoots(c[3], c[2], c[1], c[0]);
                    var oldRoots = Enumerable.Range(0, 3).Where(r => old[r, 1] == 0.0).Select(r => old[r, 0]).ToList();
                    cubics++;
                    if (oldRoots.Count == 0) continue;
                    compared++;
                    foreach (var z in oldRoots)
                        Assert.That(newRoots.Any(y => Math.Abs(y - z) <= 1e-9 * Math.Max(1.0, Math.Abs(z))), Is.True, $"Tr {Tr}, Pr {Pr}: {z} missing");
                    Assert.That(newRoots.Min(), Is.EqualTo(oldRoots.Min()).Within(1e-9 * Math.Max(1.0, Math.Abs(oldRoots.Min()))), $"Tr {Tr}, Pr {Pr}: smallest root");
                    Assert.That(newRoots.Max(), Is.EqualTo(oldRoots.Max()).Within(1e-9 * Math.Max(1.0, Math.Abs(oldRoots.Max()))), $"Tr {Tr}, Pr {Pr}: largest root");
                }
            TestContext.WriteLine($"{cubics} cubics, {compared} with a converged Newton start");
            Assert.That(compared, Is.GreaterThan(3000));
        }
    }
}
