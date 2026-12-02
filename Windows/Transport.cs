using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LightLink {
    sealed class WiFiSnapshot {
        public string Name="",Key="",Issue="";public Guid Interface;public IPAddress Address;public int Signal, InterfaceIndex;
        public bool Connected {get{return Key.Length>0&&Address!=null;}}
        public bool Same(WiFiSnapshot other){return Connected&&other!=null&&other.Connected&&Key==other.Key&&Interface==other.Interface&&InterfaceIndex==other.InterfaceIndex&&Address.Equals(other.Address);}
    }
    static class WiFi {
        public const string AccessRequired = "需要允许识别 Wi-Fi 名称";
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Info {public Guid Guid;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Description;public int State;}
        [StructLayout(LayoutKind.Sequential)] struct Ssid {public uint Length;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Bytes;}
        [StructLayout(LayoutKind.Sequential)] struct Association {public Ssid Ssid;public int BssType;[MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public byte[] Bssid;public int PhyType;public uint PhyIndex,Signal,Rx,Tx;}
        [StructLayout(LayoutKind.Sequential)] struct Security {public int Enabled,OneX,Auth,Cipher;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Connection {public int State,Mode;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Profile;public Association Association;public Security Security;}
        [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle,IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle,IntPtr reserved,out IntPtr list);
        [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr handle,ref Guid guid,int opcode,IntPtr reserved,out uint size,out IntPtr data,out int type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);
        public static WiFiSnapshot Read(){
            var result=new WiFiSnapshot();IntPtr handle=IntPtr.Zero,list=IntPtr.Zero;uint version;
            try {
                uint code=WlanOpenHandle(2,IntPtr.Zero,out version,out handle);if(code!=0){result.Issue="请开启 Windows WLAN 服务";return result;}
                if(WlanEnumInterfaces(handle,IntPtr.Zero,out list)!=0){result.Issue="暂时无法读取 Wi-Fi";return result;}
                int count=Math.Min(Marshal.ReadInt32(list),16),stride=Marshal.SizeOf(typeof(Info));
                for(int i=0;i<count;i++){
                    var item=(Info)Marshal.PtrToStructure(IntPtr.Add(list,8+i*stride),typeof(Info));if(item.State!=1)continue;
                    IntPtr data=IntPtr.Zero;uint size;int type;
                    try {
                        code=WlanQueryInterface(handle,ref item.Guid,7,IntPtr.Zero,out size,out data,out type);
                        if(code==5){result.Issue=AccessRequired;continue;}if(code!=0||size<Marshal.SizeOf(typeof(Connection)))continue;
                        var c=(Connection)Marshal.PtrToStructure(data,typeof(Connection));if(c.State!=1||c.Association.Ssid.Length>32)continue;
                        var raw=c.Association.Ssid.Bytes.Take((int)c.Association.Ssid.Length).ToArray();
                        var nic=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.Id.Trim('{','}').Equals(item.Guid.ToString(),StringComparison.OrdinalIgnoreCase));
                        var properties = nic?.GetIPProperties();
                        var address = properties?.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork &&
                            !IPAddress.IsLoopback(a.Address) && !a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))?.Address;
                        int index = properties?.GetIPv4Properties()?.Index ?? 0;
                        if(address==null || index <= 0){result.Issue="正在等待 Wi-Fi 分配地址";continue;}
                        return new WiFiSnapshot{Name=Encoding.UTF8.GetString(raw),Key=Convert.ToBase64String(raw),Interface=item.Guid,Signal=(int)c.Association.Signal,Address=address,InterfaceIndex=index};
                    }finally {if(data!=IntPtr.Zero)WlanFreeMemory(data);}
                }
            }catch {result.Issue="暂时无法读取 Wi-Fi，请检查无线网卡";}
            finally {if(list!=IntPtr.Zero)WlanFreeMemory(list);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
            return result;
        }
    }
    sealed class Reply {public int Code;public string Text="",Location;}
    sealed class BoundHttp {
        readonly WiFiSnapshot wifi;
        readonly CookieContainer cookies = new CookieContainer();

        public BoundHttp(WiFiSnapshot snapshot) { wifi = snapshot; }

        void Check() {
            if (!wifi.Same(WiFi.Read())) throw new OperationCanceledException();
        }

        public async Task<Reply> Send(Uri url, CancellationToken token, byte[] body = null, string method = "GET",
                                      int timeout = 4000, string charset = "UTF-8") {
            token.ThrowIfCancellationRequested();
            Check();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                deadline.CancelAfter(timeout);
                var ct = deadline.Token;
                try {
                    var addresses = await WiFiRoute.Resolve(url, wifi, method != "HEAD", ct).ConfigureAwait(false);
                    foreach (var address in addresses) {
                        ct.ThrowIfCancellationRequested();
                        if (!WiFiRoute.HasRoute(wifi, address)) continue;
                        Check();
                        try {
                            var reply = await Request(url, address, body, method, timeout, charset, ct).ConfigureAwait(false);
                            Check();
                            return reply;
                        } catch (WebException e) when (e.Status == WebExceptionStatus.ConnectFailure && !ct.IsCancellationRequested) {
                            // Don't replay a request that may carry credentials.
                            if (body != null || url.Query.Length != 0) break;
                        }
                    }
                    ct.ThrowIfCancellationRequested();
                    throw new SafeError("无法通过校园 Wi-Fi 访问认证服务，请检查 VPN 是否允许局域网访问");
                } catch (Exception e) when (ct.IsCancellationRequested &&
                          (e is OperationCanceledException || e is WebException || e is IOException)) {
                    token.ThrowIfCancellationRequested();
                    Check();
                    throw new TimeoutException("校园网连接超时，请检查 Wi-Fi 或 VPN 的局域网设置");
                }
            }
        }

        async Task<Reply> Request(Uri url, IPAddress address, byte[] body, string method, int timeout,
                                  string charset, CancellationToken token) {
            bool namedHost = url.HostNameType == UriHostNameType.Dns;
            var endpoint = namedHost ? new UriBuilder(url) { Host = address.ToString() }.Uri : url;
            var request = (HttpWebRequest)WebRequest.Create(endpoint);
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.KeepAlive = false;
            request.Pipelined = false;
            request.Method = method;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            request.Headers[HttpRequestHeader.CacheControl] = "no-store";
            request.UserAgent = "GinkgoLink/" + typeof(BoundHttp).Assembly.GetName().Version.ToString(3);
            // .NET Framework uses the custom Host for TLS SNI and certificate name checks.
            if (namedHost) request.Host = url.IsDefaultPort ? url.IdnHost : url.IdnHost + ":" + url.Port;
            string cookie = cookies.GetCookieHeader(url);
            if (cookie.Length > 0) request.Headers[HttpRequestHeader.Cookie] = cookie;
            request.ConnectionGroupName = "LightLink-WiFi-" + wifi.Interface + "-" + wifi.Address + "-" + url.IdnHost;
            request.ServicePoint.BindIPEndPointDelegate = (point, remote, retry) => {
                if (retry > 0 || remote.AddressFamily != AddressFamily.InterNetwork)
                    throw new SocketException((int)SocketError.AddressNotAvailable);
                return new IPEndPoint(wifi.Address, 0);
            };

            using (token.Register(request.Abort)) {
                token.ThrowIfCancellationRequested();
                if (body != null) {
                    request.ContentType = "application/x-www-form-urlencoded; charset=" + charset;
                    request.ContentLength = body.Length;
                    using (var output = await request.GetRequestStreamAsync().ConfigureAwait(false)) {
                        await output.WriteAsync(body, 0, body.Length, token).ConfigureAwait(false);
                    }
                }
                HttpWebResponse response;
                try { response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false); }
                catch (WebException e) when (e.Response is HttpWebResponse) { response = (HttpWebResponse)e.Response; }
                using (response)
                using (var input = response.GetResponseStream())
                using (var bytes = new MemoryStream()) {
                    string received = response.Headers[HttpResponseHeader.SetCookie];
                    if (!string.IsNullOrEmpty(received)) {
                        try { cookies.SetCookies(url, received); }
                        catch (CookieException) {}
                    }
                    var buffer = new byte[4096];
                    int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0) {
                        if (bytes.Length + count > 524288) throw new SafeError("登录页过大，暂不能处理");
                        bytes.Write(buffer, 0, count);
                    }
                    token.ThrowIfCancellationRequested();
                    byte[] data = bytes.ToArray();
                    string text;
                    try { text = new UTF8Encoding(false, true).GetString(data); }
                    catch (DecoderFallbackException) { text = Encoding.GetEncoding("GB18030").GetString(data); }
                    return new Reply { Code = (int)response.StatusCode, Text = text, Location = response.Headers["Location"] };
                }
            }
        }
    }
}
