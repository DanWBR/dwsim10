//    NewtonSolver: the evaluation at the accepted point is reused, and Shamanskii steps where the caller asks for them.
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
using DWSIM.MathOps.MathEx.Optimization;
using NUnit.Framework;

namespace DWSIM.Engine.SmokeTests
{
    [TestFixture]
    public class NewtonSolverReuseTests
    {
        /// <summary>
        /// Chandrasekhar's H-equation on n nodes (Kelley 1995): H_i - 1 / (1 - c/(2n) sum_j mu_i H_j / (mu_i + mu_j)) = 0,
        /// with a Jacobian that becomes singular at the solution as c goes to 1.
        /// </summary>
        static Func<double[], double[]> HEquation(int n, double c, List<double[]> calls)
        {
            var mu = Enumerable.Range(1, n).Select(i => (i - 0.5) / n).ToArray();
            return x =>
            {
                calls?.Add((double[])x.Clone());
                var f = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double s = 0;
                    for (int j = 0; j < n; j++) s += mu[i] * x[j] / (mu[i] + mu[j]);
                    f[i] = x[i] - 1.0 / (1.0 - c / (2.0 * n) * s);
                }
                return f;
            };
        }

        static double[] Solve(Func<double[], double[]> f, int n, bool shamanskii)
        {
            var solver = new NewtonSolver { Tolerance = 1e-20, MaxIterations = 200, UseShamanskii = shamanskii };
            return solver.Solve(f, Enumerable.Repeat(1.0, n).ToArray());
        }

        /// <summary>F is never asked twice in a row at the same point: the line search's last evaluation is reused.</summary>
        [Test]
        public void TheSameFunctionValueIsNeverComputedTwiceInARow()
        {
            foreach (bool shamanskii in new[] { false, true })
            {
                var calls = new List<double[]>();
                var x = Solve(HEquation(20, 0.9, calls), 20, shamanskii);
                int repeats = 0;
                for (int k = 1; k < calls.Count; k++)
                    if (calls[k].SequenceEqual(calls[k - 1])) repeats++;
                TestContext.WriteLine($"Shamanskii {shamanskii}: {calls.Count} evaluations, {repeats} repeated");
                Assert.That(repeats, Is.EqualTo(0));
                Assert.That(HEquation(20, 0.9, null)(x).Max(Math.Abs), Is.LessThan(1e-9));
            }
        }

        /// <summary>
        /// With UseShamanskii the solver reaches the same solution with fewer evaluations of F, the regular case and the
        /// nearly singular one alike.
        /// </summary>
        [TestCase(0.9)]
        [TestCase(0.9999)]
        public void ShamanskiiStepsReachTheSameSolutionForLess(double c)
        {
            const int n = 40;
            var newton = new List<double[]>();
            var shamanskii = new List<double[]>();
            var x1 = Solve(HEquation(n, c, newton), n, false);
            var x2 = Solve(HEquation(n, c, shamanskii), n, true);
            TestContext.WriteLine($"c = {c}: Newton {newton.Count} evaluations, Shamanskii {shamanskii.Count}");
            for (int i = 0; i < n; i++) Assert.That(x2[i], Is.EqualTo(x1[i]).Within(1e-7 * Math.Abs(x1[i])));
            Assert.That(shamanskii.Count, Is.LessThan(newton.Count));
        }

        /// <summary>
        /// Bratu's problem on 60 nodes (u'' + exp(u) = 0, u(0) = u(1) = 0), a tridiagonal system solved with BlockSize = 1:
        /// the Shamanskii steps go through the block solve, as the Newton steps do, and reach the same solution for less.
        /// </summary>
        [Test]
        public void ShamanskiiStepsUseTheBlockSolve()
        {
            const int n = 60;
            double h = 1.0 / (n + 1);
            int calls = 0;
            Func<double[], double[]> bratu = u =>
            {
                calls++;
                var f = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double left = i > 0 ? u[i - 1] : 0.0, right = i < n - 1 ? u[i + 1] : 0.0;
                    f[i] = (left - 2 * u[i] + right) / (h * h) + Math.Exp(u[i]);
                }
                return f;
            };
            double[] Run(bool shamanskii)
            {
                calls = 0;
                var solver = new NewtonSolver { Tolerance = 1e-16, MaxIterations = 100, UseShamanskii = shamanskii, BlockSize = 1 };
                return solver.Solve(bratu, Enumerable.Repeat(0.1, n).ToArray());
            }
            var x1 = Run(false); int newton = calls;
            var x2 = Run(true); int sham = calls;
            TestContext.WriteLine($"Bratu, n = {n}: Newton {newton} evaluations, Shamanskii {sham}");
            for (int i = 0; i < n; i++) Assert.That(x2[i], Is.EqualTo(x1[i]).Within(1e-7));
            Assert.That(sham, Is.LessThan(newton));
        }
    }
}
