// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Who may reach the API (ApiServer.cs): this PC itself, always, and the
// networks it is on. The user, 12 December 2026: connections "should ONLY be
// allowed from the same network, in this case its 192.168.115.*", detected,
// "but include an over ride field in the settings panel", since a PC may be
// on more than one; and a reverse proxy on that network carries people from
// the internet in, so it is the password, not the address, that keeps them out.
//
// A network is an address and how many of its leading bits must match: typed
// as "192.168.115.*", "192.168.115.0/24", or one address, "192.168.115.7".

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace OpenGD77Companion.Core
{
    public sealed class ApiNetwork
    {
        public IPAddress Address;   // the network's first address: its host bits are 0
        public int Prefix;          // the bits that must match
        public string Interface = "";   // detected: the PC's network connection it is on ("Ethernet")
        public IPAddress Own;       // detected: this PC's address on it

        public bool Contains(IPAddress a)
        {
            a = ApiNetworks.Plain(a);
            if (a == null || a.AddressFamily != Address.AddressFamily)
            {
                return false;
            }
            byte[] x = a.GetAddressBytes(), net = Address.GetAddressBytes();
            for (int bit = 0; bit < Prefix; bit++)
            {
                int mask = 0x80 >> (bit % 8);
                if ((x[bit / 8] & mask) != (net[bit / 8] & mask))
                {
                    return false;
                }
            }
            return true;
        }

        public override string ToString()
        {
            int whole = (Address.AddressFamily == AddressFamily.InterNetwork) ? 32 : 128;
            return (Prefix == whole) ? Address.ToString() : Address + "/" + Prefix.ToString(CultureInfo.InvariantCulture);
        }
    }

    public static class ApiNetworks
    {
        // An IPv4 address carried as IPv6 (a dual-mode socket's way) as the IPv4 it is.
        public static IPAddress Plain(IPAddress a)
        {
            if (a != null && a.AddressFamily == AddressFamily.InterNetworkV6 && a.IsIPv4MappedToIPv6)
            {
                return a.MapToIPv4();
            }
            return a;
        }

        // This PC always; otherwise one of the networks.
        public static bool Allows(IList<ApiNetwork> nets, IPAddress a)
        {
            a = Plain(a);
            if (a == null)
            {
                return false;
            }
            if (IPAddress.IsLoopback(a))
            {
                return true;
            }
            if (nets != null)
            {
                foreach (ApiNetwork n in nets)
                {
                    if (n.Contains(a))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // The networks typed, separated by commas, semicolons or spaces. Null,
        // with a problem in words, when one cannot be read.
        public static List<ApiNetwork> Parse(string text, out string problem)
        {
            problem = null;
            var list = new List<ApiNetwork>();
            foreach (string part in (text ?? "").Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                ApiNetwork n = ParseOne(part);
                if (n == null)
                {
                    problem = "\"" + part + "\" is not a network. Type it like 192.168.115.* or 192.168.115.0/24.";
                    return null;
                }
                list.Add(n);
            }
            return list;
        }

        private static ApiNetwork ParseOne(string part)
        {
            string text = part.Trim();
            int prefix = -1;
            int slash = text.IndexOf('/');
            if (slash >= 0)
            {
                if (!int.TryParse(text.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out prefix))
                {
                    return null;
                }
                text = text.Substring(0, slash);
            }
            else if (text.IndexOf('*') >= 0)
            {
                // 192.168.115.* and 192.168.*.*: the stars at the end only.
                string[] parts = text.Split('.');
                if (parts.Length != 4)
                {
                    return null;
                }
                int stars = 0;
                for (int i = 3; i >= 0 && parts[i] == "*"; i--)
                {
                    parts[i] = "0";
                    stars++;
                }
                if (stars == 0 || Array.IndexOf(parts, "*") >= 0)
                {
                    return null;
                }
                text = string.Join(".", parts);
                prefix = 32 - 8 * stars;
            }
            IPAddress a;
            if (!IPAddress.TryParse(text, out a))
            {
                return null;
            }
            if (a.AddressFamily == AddressFamily.InterNetwork && text.Split('.').Length != 4)
            {
                return null;   // "10.1" would be read as 10.0.0.1
            }
            int whole = (a.AddressFamily == AddressFamily.InterNetwork) ? 32 : 128;
            if (prefix < 0)
            {
                prefix = whole;
            }
            if (prefix > whole)
            {
                return null;
            }
            return new ApiNetwork { Address = Masked(a, prefix), Prefix = prefix };
        }

        private static IPAddress Masked(IPAddress a, int prefix)
        {
            byte[] b = a.GetAddressBytes();
            for (int bit = prefix; bit < b.Length * 8; bit++)
            {
                b[bit / 8] &= (byte)~(0x80 >> (bit % 8));
            }
            return new IPAddress(b);
        }

        // The IPv4 networks this PC is on: of the connections that are up
        // (not the loopback, not a tunnel, not a link-local address), those
        // with a way to the internet (a gateway) when there are any, since a
        // PC's virtual adapters seldom have one; otherwise all of them.
        public static List<ApiNetwork> Detect()
        {
            var withGateway = new List<ApiNetwork>();
            var without = new List<ApiNetwork>();
            NetworkInterface[] all;
            try
            {
                all = NetworkInterface.GetAllNetworkInterfaces();
            }
            catch (NetworkInformationException)
            {
                return without;
            }
            foreach (NetworkInterface ni in all)
            {
                try
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }
                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool gateway = false;
                    foreach (GatewayIPAddressInformation g in props.GatewayAddresses)
                    {
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                        {
                            gateway = true;
                        }
                    }
                    foreach (UnicastIPAddressInformation u in props.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(u.Address))
                        {
                            continue;
                        }
                        byte[] b = u.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254)
                        {
                            continue; // no DHCP answered: not a network anyone else is on
                        }
                        int prefix = PrefixOf(u);
                        if (prefix <= 0)
                        {
                            continue;
                        }
                        var n = new ApiNetwork { Address = Masked(u.Address, prefix), Prefix = prefix, Interface = ni.Name, Own = u.Address };
                        List<ApiNetwork> into = gateway ? withGateway : without;
                        if (!into.Exists(x => x.Address.Equals(n.Address) && x.Prefix == n.Prefix))
                        {
                            into.Add(n);
                        }
                    }
                }
                catch (NetworkInformationException)
                {
                    // That connection cannot be read; the others can.
                }
                catch (NotImplementedException)
                {
                    // Mono, for some properties.
                }
                catch (PlatformNotSupportedException)
                {
                }
            }
            return (withGateway.Count > 0) ? withGateway : without;
        }

        private static int PrefixOf(UnicastIPAddressInformation u)
        {
            IPAddress mask = null;
            try
            {
                mask = u.IPv4Mask;
            }
            catch (NotImplementedException)
            {
            }
            if (mask == null || mask.Equals(IPAddress.Any))
            {
                return 24; // a home network, when the mask cannot be read
            }
            int bits = 0;
            foreach (byte b in mask.GetAddressBytes())
            {
                for (int i = 7; i >= 0; i--)
                {
                    if ((b & (1 << i)) == 0)
                    {
                        return bits;
                    }
                    bits++;
                }
            }
            return bits;
        }

        // "192.168.115.0/24, 10.0.0.0/8"
        public static string Describe(IList<ApiNetwork> nets)
        {
            var parts = new List<string>();
            foreach (ApiNetwork n in nets)
            {
                parts.Add(n.ToString());
            }
            return string.Join(", ", parts.ToArray());
        }

        // This PC's addresses on those networks, for saying where the API is:
        // of those detected, the ones inside the networks allowed.
        public static List<IPAddress> OwnAddresses(IList<ApiNetwork> allowed, IList<ApiNetwork> detected)
        {
            var list = new List<IPAddress>();
            foreach (ApiNetwork d in detected)
            {
                if (d.Own != null && Allows(allowed, d.Own) && !list.Contains(d.Own))
                {
                    list.Add(d.Own);
                }
            }
            return list;
        }
    }
}
