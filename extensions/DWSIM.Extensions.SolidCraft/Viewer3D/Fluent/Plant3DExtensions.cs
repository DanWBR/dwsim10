//    Copyright 2026 Daniel Wagner O. de Medeiros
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

namespace DWSIM.Extensions.SolidCraft.Viewer3D.Fluent
{
    /// <summary>
    /// The entry to the DWSIM 3D plant from a Fluent API flowsheet. This is the only code of the
    /// extension that needs the Fluent API, so it sits in a file of its own. The classic (.NET
    /// Framework) build of DWSIM compiles it into the Fluent API assembly instead, because there the
    /// Fluent API already references a unit operation that references this extension.
    /// </summary>
    public static class Plant3DExtensions
    {
        /// <summary>The 3D plant of the flowsheet: <c>fs.Plant3D().Place("V-100", 10, 5)</c>.</summary>
        public static Plant3D Plant3D(this DWSIM.Automation.FluentAPI.Flowsheet flowsheet)
        {
            if (flowsheet == null) throw new ArgumentNullException(nameof(flowsheet));
            return Fluent.Plant3D.Of(flowsheet.Inner);
        }
    }
}
