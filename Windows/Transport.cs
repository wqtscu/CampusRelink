using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LightLink {
    sealed class WiFiSnapshot {
        public string Name="",Key="",Issue="";public Guid Interface;public IPAddress Address;public int Signal;
        public bool Connected {get{return Key.Length>0&&Address!=null;}}
        public bool Same(WiFiSnapshot other){return Connected&&other!=null&&other.Connected&&Key==other.Key&&Interface==other.Interface&&Address.Equals(other.Address);}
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
                        var address=nic?.GetIPProperties().UnicastAddresses.FirstOrDefault(a=>a.Address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a.Address)&&!a.Address.ToString().StartsWith("169.254."))?.Address;
                        if(address==null){result.Issue="正在等待 Wi-Fi 分配地址";continue;}
                        return new WiFiSnapshot{Name=Encoding.UTF8.GetString(raw),Key=Convert.ToBase64String(raw),Interface=item.Guid,Signal=(int)c.Association.Signal,Address=address};
                    }finally {if(data!=IntPtr.Zero)WlanFreeMemory(data);}
                }
            }catch {result.Issue="暂时无法读取 Wi-Fi，请检查无线网卡";}
            finally {if(list!=IntPtr.Zero)WlanFreeMemory(list);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
            return result;
        }
    }
    sealed class Reply {public int Code;public string Text="",Location;}
    sealed class BoundHttp {
        readonly WiFiSnapshot wifi;readonly CookieContainer cookies=new CookieContainer();
        public BoundHttp(WiFiSnapshot snapshot){wifi=snapshot;}
        public void Check(){if(!wifi.Same(WiFi.Read()))throw new OperationCanceledException();}
        public async Task<Reply> Send(Uri url,CancellationToken token,byte[] body=null,string method="GET",int timeout=4000,string charset="UTF-8"){
            Check();var r=await Request(url,token,body,method,timeout,wifi.Address,cookies,charset).ConfigureAwait(false);Check();return r;
        }
        public static async Task<Reply> Request(Uri url,CancellationToken token,byte[] body=null,string method="GET",int timeout=4000,IPAddress local=null,CookieContainer cookies=null,string charset="UTF-8"){
            using(var bound=CancellationTokenSource.CreateLinkedTokenSource(token)){
                bound.CancelAfter(timeout);var ct=bound.Token;
                var req=(HttpWebRequest)WebRequest.Create(url);req.Proxy=null;req.AllowAutoRedirect=false;req.KeepAlive=false;req.Method=method;req.Timeout=timeout;req.ReadWriteTimeout=timeout;req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);req.Headers[HttpRequestHeader.CacheControl]="no-store";
                req.UserAgent="GinkgoLink/1.0.2";if(cookies!=null)req.CookieContainer=cookies;
                if(local!=null){req.ConnectionGroupName="LightLink-WiFi-"+local;req.ServicePoint.BindIPEndPointDelegate=(sp,remote,retry)=>new IPEndPoint(local,0);}
                using(ct.Register(()=>req.Abort())){
                    try {
                        if(body!=null){req.ContentType="application/x-www-form-urlencoded; charset="+charset;req.ContentLength=body.Length;using(var output=await req.GetRequestStreamAsync()){await output.WriteAsync(body,0,body.Length,ct);}}
                        HttpWebResponse response;
                        try{response=(HttpWebResponse)await req.GetResponseAsync();}catch(WebException e){ct.ThrowIfCancellationRequested();if(e.Response==null)throw;response=(HttpWebResponse)e.Response;}
                        using(response)using(var input=response.GetResponseStream())using(var bytes=new MemoryStream()){
                            byte[] buffer=new byte[4096];int n;
                            while((n=await input.ReadAsync(buffer,0,buffer.Length,ct))>0){if(bytes.Length+n>524288)throw new SafeError("登录页过大，暂不能处理");bytes.Write(buffer,0,n);}
                            ct.ThrowIfCancellationRequested();byte[] data=bytes.ToArray();string text;
                            try{text=new UTF8Encoding(false,true).GetString(data);}catch(DecoderFallbackException){text=Encoding.GetEncoding("GB18030").GetString(data);}
                            return new Reply{Code=(int)response.StatusCode,Text=text,Location=response.Headers["Location"]};
                        }
                    }catch(WebException){ct.ThrowIfCancellationRequested();throw;}
                }
            }
        }
    }
}
