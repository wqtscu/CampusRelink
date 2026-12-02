using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LightLink {
    static class WiFiRoute {
        const ushort IPv4 = 2;
        const ushort AddressRecord = 1;
        const ulong BypassDnsCache = 0x8;
        const ulong NoMulticastDns = 0x800;
        const int InterfaceDnsTimeout = 1000;

        // SOCKADDR_INET is a union. Only the IPv4 members are used here.
        [StructLayout(LayoutKind.Explicit, Size = 28)]
        struct SocketAddress {
            [FieldOffset(0)] public ushort Family;
            [FieldOffset(4)] public uint Address;
        }

        [StructLayout(LayoutKind.Explicit, Size = 104)]
        struct Route {
            [FieldOffset(8)] public int InterfaceIndex;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DnsRequest {
            public uint Version;
            public string Name;
            public ushort Type;
            public ulong Options;
            public IntPtr Servers;
            public int InterfaceIndex;
            public IntPtr Completion, Context;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DnsResult {
            public uint Version, Status;
            public ulong Options;
            public IntPtr Records, Reserved;
        }

        // DNS_RECORDW header followed by the first member of DNS_A_DATA.
        [StructLayout(LayoutKind.Sequential)]
        struct DnsRecord {
            public IntPtr Next, Name;
            public ushort Type, DataLength;
            public uint Flags, Ttl, Reserved, Address;
        }

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        static extern uint GetBestRoute2(IntPtr luid, int index, ref SocketAddress source,
                                         ref SocketAddress destination, uint options, out Route route,
                                         out SocketAddress bestSource);

        [DllImport("dnsapi.dll", ExactSpelling = true)]
        static extern int DnsQueryEx(ref DnsRequest request, ref DnsResult result, IntPtr cancel);

        [DllImport("dnsapi.dll", ExactSpelling = true)]
        static extern void DnsRecordListFree(IntPtr records, int freeType);

        static SocketAddress ToSocketAddress(IPAddress address) {
            return new SocketAddress { Family = IPv4, Address = BitConverter.ToUInt32(address.GetAddressBytes(), 0) };
        }

        internal static bool HasRoute(WiFiSnapshot wifi, IPAddress address) {
            if (wifi.InterfaceIndex <= 0 || address.AddressFamily != AddressFamily.InterNetwork) return false;
            var source = ToSocketAddress(wifi.Address);
            var destination = ToSocketAddress(address);
            return GetBestRoute2(IntPtr.Zero, wifi.InterfaceIndex, ref source, ref destination, 0,
                                 out Route route, out _) == 0 && route.InterfaceIndex == wifi.InterfaceIndex;
        }

        static IPAddress[] Query(string host, int index) {
            var request = new DnsRequest {
                Version = 1, Name = host, Type = AddressRecord, InterfaceIndex = index,
                Options = BypassDnsCache | NoMulticastDns
            };
            var result = new DnsResult { Version = 1 };
            try {
                if (DnsQueryEx(ref request, ref result, IntPtr.Zero) != 0 || result.Status != 0) return Array.Empty<IPAddress>();
                var addresses = new List<IPAddress>();
                for (IntPtr item = result.Records; item != IntPtr.Zero;) {
                    var record = Marshal.PtrToStructure<DnsRecord>(item);
                    if (record.Type == AddressRecord && record.DataLength == 4 && (record.Flags & 3) == 1)
                        addresses.Add(new IPAddress(record.Address));
                    item = record.Next;
                }
                return addresses.Where(Usable).Distinct().ToArray();
            } finally {
                if (result.Records != IntPtr.Zero) DnsRecordListFree(result.Records, 1);
            }
        }

        static bool Usable(IPAddress address) {
            if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address)) return false;
            var bytes = address.GetAddressBytes();
            return bytes[0] > 0 && bytes[0] < 224 && !(bytes[0] == 169 && bytes[1] == 254);
        }

        public static async Task<IPAddress[]> Resolve(Uri url, WiFiSnapshot wifi, bool preferWiFiDns, CancellationToken token) {
            if (IPAddress.TryParse(url.DnsSafeHost, out IPAddress literal)) return new[] { literal };
            if (preferWiFiDns) {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                    deadline.CancelAfter(InterfaceDnsTimeout);
                    // DnsQueryEx is synchronous here. A late result is discarded.
                    var lookup = Task.Run(() => Query(url.IdnHost, wifi.InterfaceIndex), deadline.Token);
                    try {
                        var scoped = await AwaitLookup(lookup, deadline.Token).ConfigureAwait(false);
                        if (scoped.Length > 0) return scoped;
                    } catch (OperationCanceledException) when (!token.IsCancellationRequested) {}
                }
            }
            // The Windows resolver can apply VPN DNS policy. The eventual HTTP
            // connection still requires a route from the campus Wi-Fi address.
            token.ThrowIfCancellationRequested();
            try {
                var system = await AwaitLookup(Dns.GetHostAddressesAsync(url.IdnHost), token).ConfigureAwait(false);
                var addresses = system.Where(Usable).Distinct().ToArray();
                if (addresses.Length > 0) return addresses;
            } catch (SocketException) when (!token.IsCancellationRequested) {}
            token.ThrowIfCancellationRequested();
            throw new SafeError("无法解析登录地址，请检查校园 Wi-Fi 或 VPN 的 DNS 设置");
        }

        static async Task<IPAddress[]> AwaitLookup(Task<IPAddress[]> lookup, CancellationToken token) {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => cancelled.TrySetResult(true))) {
                if (await Task.WhenAny(lookup, cancelled.Task).ConfigureAwait(false) != lookup) {
                    // Observe a possible DNS failure after giving up on its result.
                    _ = lookup.ContinueWith(task => { var ignored = task.Exception; }, CancellationToken.None,
                                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                                            TaskScheduler.Default);
                    token.ThrowIfCancellationRequested();
                }
                return await lookup.ConfigureAwait(false);
            }
        }
    }
}
