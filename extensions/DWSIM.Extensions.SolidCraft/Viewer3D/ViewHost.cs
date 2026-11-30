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
using System.Net;
using System.Net.Sockets;
using System.Threading;
using DWSIM.Interfaces;
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The screens of the control room: one port on the network where read-only 3D windows connect with a
    /// password, as many as the limit, each served by a link of its own (role "view": it looks, selects and
    /// shows trends, and nothing it sends changes the flowsheet). Optionally over TLS. It runs until it is
    /// stopped, whether the 3D window of this computer is open or not; a headless digital twin starts it too.
    /// </summary>
    public static class ViewHost
    {
        public const int DefaultPort = 4852;

        sealed class Host
        {
            public TcpListener Listener;
            public readonly List<FlowsheetLink> Screens = new List<FlowsheetLink>();
            public string Password;
            public bool Tls;
            public int Max;
            public int Port;
            public volatile bool Running;
        }

        static readonly Dictionary<IFlowsheet, Host> Hosts = new Dictionary<IFlowsheet, Host>();

        /// <summary>Raised when the screens start or stop, or a screen comes or goes.</summary>
        public static event Action<IFlowsheet> Changed;

        /// <summary>A line for the log of whoever started the screens.</summary>
        public static event Action<IFlowsheet, string> Log;

        static void Raise(IFlowsheet fs)
        {
            try { Changed?.Invoke(fs); } catch (Exception) { }
        }

        static void Say(IFlowsheet fs, string text)
        {
            try { Log?.Invoke(fs, text); } catch (Exception) { }
        }

        /// <summary>Starts the screens of a flowsheet (stopping the ones it had); throws when the port is taken.</summary>
        public static void Start(IFlowsheet fs, int port, string password, bool tls, int max = 8)
        {
            if (string.IsNullOrEmpty(password) || password.Length < 4) throw new ArgumentException("the password of the screens must have at least 4 characters");
            Stop(fs);
            if (tls) LinkTls.Certificate();
            var host = new Host { Password = password, Tls = tls, Max = Math.Max(1, max) };
            host.Listener = new TcpListener(IPAddress.Any, port);
            host.Listener.Start();
            host.Port = ((IPEndPoint)host.Listener.LocalEndpoint).Port;
            host.Running = true;
            lock (Hosts) Hosts[fs] = host;
            new Thread(() => Accept(fs, host)) { IsBackground = true, Name = "DWSIM 3D screens" }.Start();
            Say(fs, "Screens of the control room listening on port " + host.Port + (tls ? " over TLS" : ""));
            Raise(fs);
        }

        static void Accept(IFlowsheet fs, Host host)
        {
            while (host.Running)
            {
                TcpClient c;
                try { c = host.Listener.AcceptTcpClient(); }
                catch (Exception) { break; }
                lock (host.Screens)
                {
                    if (host.Screens.Count >= host.Max)
                    {
                        try { c.Close(); } catch (Exception) { }
                        Say(fs, "A screen was turned away: " + host.Max + " are connected already");
                        continue;
                    }
                }
                var link = new FlowsheetLink(fs, host.Password, FlowsheetLink.RoleView, 0);
                if (host.Tls) link.Certificate = LinkTls.Certificate();
                link.Connected += (s, e) => { Say(fs, "Screen '" + link.StationName + "' connected"); Raise(fs); };
                link.Disconnected += (s, e) =>
                {
                    lock (host.Screens) host.Screens.Remove(link);
                    try { link.Stop(); } catch (Exception) { }
                    Say(fs, "Screen '" + (link.StationName ?? "?") + "' left");
                    Raise(fs);
                };
                // a window that never says hello right closes, and its link with it
                link.Log += text => Say(fs, text);
                lock (host.Screens) host.Screens.Add(link);
                link.Adopt(c);
                new Timer(_ =>
                {
                    if (link.IsConnected) return;
                    lock (host.Screens) { if (!host.Screens.Remove(link)) return; }
                    try { link.Stop(); } catch (Exception) { }
                }, null, 15000, Timeout.Infinite);
            }
        }

        public static void Stop(IFlowsheet fs)
        {
            Host host;
            lock (Hosts)
            {
                if (!Hosts.TryGetValue(fs, out host)) return;
                Hosts.Remove(fs);
            }
            host.Running = false;
            try { host.Listener.Stop(); } catch (Exception) { }
            List<FlowsheetLink> screens;
            lock (host.Screens) { screens = host.Screens.ToList(); host.Screens.Clear(); }
            foreach (var l in screens) { try { l.Stop(); } catch (Exception) { } }
            Say(fs, "Screens of the control room stopped");
            Raise(fs);
        }

        public static bool IsRunning(IFlowsheet fs)
        {
            lock (Hosts) return Hosts.ContainsKey(fs);
        }

        /// <summary>The names of the screens connected now.</summary>
        public static List<string> Connected(IFlowsheet fs)
        {
            Host host;
            lock (Hosts) { if (!Hosts.TryGetValue(fs, out host)) return new List<string>(); }
            lock (host.Screens) return host.Screens.Where(l => l.IsConnected).Select(l => l.StationName ?? "Screen").ToList();
        }

        /// <summary>{running, port, addresses, tls, fingerprint, screens}: what the window of this computer shows.</summary>
        public static JObject Status(IFlowsheet fs)
        {
            Host host;
            lock (Hosts) Hosts.TryGetValue(fs, out host);
            var m = SceneProtocol.Message(SceneProtocol.ViewStatus);
            m["running"] = host != null;
            if (host != null)
            {
                m["port"] = host.Port;
                m["addresses"] = new JArray(FieldStationHost.Addresses());
                m["tls"] = host.Tls;
                if (host.Tls) { m["fingerprint"] = LinkTls.Fingerprint(LinkTls.Certificate()); m["certificate"] = LinkTls.CertificateFile; }
                m["screens"] = new JArray(Connected(fs));
                m["max"] = host.Max;
            }
            return m;
        }
    }
}
