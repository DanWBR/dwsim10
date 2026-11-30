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
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The field station of a flowsheet: a second link that listens on the network, at a set port
    /// and with a password, for the 3D window of the field operator on another computer. It runs
    /// until it is stopped, whether the 3D window of this computer stays open or not; the board
    /// operator works on the Operator Training panel meanwhile. One station per flowsheet.
    /// </summary>
    public static class FieldStationHost
    {
        public const int DefaultPort = 4851;

        static readonly Dictionary<IFlowsheet, FlowsheetLink> Stations = new Dictionary<IFlowsheet, FlowsheetLink>();

        /// <summary>Raised when a station starts, stops, or its window comes or goes.</summary>
        public static event Action<IFlowsheet> Changed;

        static void Raise(IFlowsheet fs)
        {
            try { Changed?.Invoke(fs); } catch (Exception) { }
        }

        /// <summary>Starts the station of a flowsheet (stopping the one it had); throws when the port is taken.</summary>
        public static FlowsheetLink Start(IFlowsheet fs, int port, string password, bool tls = false)
        {
            // an operator training session asks whether someone is in the field, to run in real time
            DWSIM.GlobalSettings.Settings.FieldStationActive = f => f is IFlowsheet flowsheet && Get(flowsheet)?.IsConnected == true;
            // the board speaks to the field on the radio
            DWSIM.GlobalSettings.Settings.FieldRadioToField = (f, text, who) =>
            {
                var station = f is IFlowsheet flowsheet ? Get(flowsheet) : null;
                if (station == null || !station.IsConnected) return;
                var m = SceneProtocol.Message(SceneProtocol.FieldRadio);
                m["text"] = text;
                m["who"] = who;
                station.Send(m);
            };
            Stop(fs);
            var link = new FlowsheetLink(fs, password, FlowsheetLink.RoleField, port);
            if (tls) link.Certificate = LinkTls.Certificate();
            link.Connected += (s, e) => Raise(fs);
            link.Disconnected += (s, e) => Raise(fs);
            link.Start();
            lock (Stations) Stations[fs] = link;
            Raise(fs);
            return link;
        }

        public static void Stop(IFlowsheet fs)
        {
            FlowsheetLink link;
            lock (Stations)
            {
                if (!Stations.TryGetValue(fs, out link)) return;
                Stations.Remove(fs);
            }
            link.Stop();
            Raise(fs);
        }

        /// <summary>The station of a flowsheet, or null.</summary>
        public static FlowsheetLink Get(IFlowsheet fs)
        {
            lock (Stations) return Stations.TryGetValue(fs, out var link) ? link : null;
        }

        /// <summary>{running, port, addresses, connected, name}: what the window of this computer shows.</summary>
        public static JObject Status(IFlowsheet fs)
        {
            var link = Get(fs);
            var m = SceneProtocol.Message(SceneProtocol.StationStatus);
            m["running"] = link != null;
            if (link != null)
            {
                m["port"] = link.Port;
                m["addresses"] = new JArray(Addresses());
                m["connected"] = link.IsConnected;
                m["tls"] = link.Certificate != null;
                if (link.Certificate != null) m["fingerprint"] = LinkTls.Fingerprint(link.Certificate);
                if (link.IsConnected && link.StationName != null) m["name"] = link.StationName;
            }
            return m;
        }

        /// <summary>The IPv4 addresses of this computer's working network cards, to type in the field.</summary>
        public static List<string> Addresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork) list.Add(a.Address.ToString());
                }
            }
            catch (Exception) { }
            return list.Distinct().ToList();
        }
    }
}
