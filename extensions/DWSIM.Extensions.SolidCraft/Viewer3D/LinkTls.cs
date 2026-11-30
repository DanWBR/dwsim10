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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The certificate the 3D links speak TLS with to windows on other computers: made once for this user
    /// (RSA 2048, self-signed, ten years) and kept in the user's local application data, with its public
    /// part as link.crt for the remote windows to pin. A window that has the file checks the certificate;
    /// one that hasn't still encrypts and shows the fingerprint to compare.
    /// </summary>
    public static class LinkTls
    {
        static readonly object Gate = new object();
        static X509Certificate2 cached;

        /// <summary>The name the remote windows check the certificate against.</summary>
        public const string HostName = "dwsim-3d-link";

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DWSIM", "Viewer3D", "tls");

        /// <summary>The public certificate (PEM) to copy to the remote windows.</summary>
        public static string CertificateFile => Path.Combine(Folder, "link.crt");

        public static X509Certificate2 Certificate()
        {
            lock (Gate)
            {
                if (cached != null) return cached;
                var pfx = Path.Combine(Folder, "link.pfx");
                if (!File.Exists(pfx))
                {
                    Directory.CreateDirectory(Folder);
                    using (var rsa = RSA.Create(2048))
                    {
                        var req = new CertificateRequest("CN=DWSIM 3D link", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
                        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
                        var san = new SubjectAlternativeNameBuilder();
                        // the name the windows check (TLSOptions.client in Godot): the same whatever the computer
                        san.AddDnsName(HostName);
                        san.AddDnsName("localhost");
                        try { san.AddDnsName(Environment.MachineName); } catch (Exception) { }
                        req.CertificateExtensions.Add(san.Build());
                        using (var made = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10)))
                        {
                            File.WriteAllBytes(pfx, made.Export(X509ContentType.Pfx));
                            File.WriteAllText(CertificateFile, Pem(made));
                        }
                    }
                }
                // loaded from the file, so the key is not an ephemeral one the TLS stack can't use
                cached = new X509Certificate2(pfx, (string)null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
                if (!File.Exists(CertificateFile)) File.WriteAllText(CertificateFile, Pem(cached));
                return cached;
            }
        }

        static string Pem(X509Certificate2 cert)
        {
            var b64 = Convert.ToBase64String(cert.Export(X509ContentType.Cert));
            var sb = new StringBuilder("-----BEGIN CERTIFICATE-----\n");
            for (var i = 0; i < b64.Length; i += 64) sb.Append(b64.Substring(i, Math.Min(64, b64.Length - i))).Append('\n');
            return sb.Append("-----END CERTIFICATE-----\n").ToString();
        }

        /// <summary>The SHA-256 of the certificate, in pairs of hex digits, as the remote window shows it.</summary>
        public static string Fingerprint(X509Certificate2 cert)
        {
            using (var sha = SHA256.Create())
                return string.Join(":", sha.ComputeHash(cert.RawData).Select(b => b.ToString("X2")));
        }
    }
}
