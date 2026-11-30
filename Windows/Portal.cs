using System;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;

namespace LightLink {
    enum PortalState {Unknown=-1,Login=0,Online=1}
    sealed class ParsedPage {public Recipe Recipe;public Uri Address;public Dictionary<string,string> Hidden=new Dictionary<string,string>();}
    static class Portal {
        public const string Campus="http://172.16.0.92/";
        static MatchCollection Matches(string pattern,string text){return Regex.Matches(text,pattern,RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromSeconds(1));}
        static Dictionary<string,string> Attr(string text) {
            var a=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(Match m in Matches("([a-zA-Z_][a-zA-Z0-9_:-]*)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))",text))a[m.Groups[1].Value]=WebUtility.HtmlDecode(m.Groups[2].Success?m.Groups[2].Value:m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value);
            return a;
        }
        static string Get(Dictionary<string,string> a,string key,string fallback=""){string v;return a.TryGetValue(key,out v)?v:fallback;}
        public static bool Allowed(Uri u) {
            if(u==null||!u.IsAbsoluteUri||u.UserInfo.Length>0||u.Host.Length==0||u.Fragment.Length>0)return false;
            if(u.IsLoopback||u.Host.EndsWith(".localhost",StringComparison.OrdinalIgnoreCase))return false;
            IPAddress ip;
            if(IPAddress.TryParse(u.Host,out ip)){
                if(IPAddress.IsLoopback(ip)||ip.IsIPv6LinkLocal||ip.Equals(IPAddress.Any)||ip.Equals(IPAddress.IPv6Any))return false;
                var b=ip.GetAddressBytes();if(b.Length==4&&(b[0]==169&&b[1]==254||b[0]>=224||b[0]==0))return false;
            }
            if(u.Scheme=="https")return true;
            if(u.Scheme!="http"||!IPAddress.TryParse(u.Host,out ip))return false;
            var p=ip.GetAddressBytes();return p.Length==4&&(p[0]==10||p[0]==172&&p[1]>=16&&p[1]<=31||p[0]==192&&p[1]==168);
        }
        public static bool SameOrigin(Uri a,Uri b){return a.Scheme==b.Scheme&&a.Host.Equals(b.Host,StringComparison.OrdinalIgnoreCase)&&a.Port==b.Port;}
        public static Dictionary<string,object> Object(string text){
            text=text.Trim().TrimStart('\ufeff');
            if(!text.StartsWith("{")){
                var m=Regex.Match(text,@"^(?:cg|dr1000)\s*\(\s*(\{.*\})\s*\)\s*;?$",RegexOptions.Singleline,TimeSpan.FromSeconds(1));
                if(!m.Success)return null;text=m.Groups[1].Value;
            }
            try{return Json.Read<Dictionary<string,object>>(text);}catch{return null;}
        }
        public static PortalState CampusState(string text){
            var obj=Object(text);object value;
            if(obj!=null&&obj.TryGetValue("result",out value)){
                if(value is bool)return PortalState.Unknown;
                if(value is string){if((string)value=="0")return PortalState.Login;if((string)value=="1"||(string)value=="ok")return PortalState.Online;return PortalState.Unknown;}
                if(value is int||value is long||value is decimal||value is double){double n=Convert.ToDouble(value);if(n==0)return PortalState.Login;if(n==1)return PortalState.Online;}
                return PortalState.Unknown;
            }
            return PortalState.Unknown;
        }
        public static PortalState State(string text){
            var state = CampusState(text);
            if(state != PortalState.Unknown) return state;
            if(Matches(@"<!--\s*Dr\.COM(?:1\.0)?WebLoginID_[13]\.htm\s*-->",text).Count>0)return PortalState.Online;
            if(text.IndexOf("dr.com",StringComparison.OrdinalIgnoreCase)>=0&&text.Contains("DDDDD")&&text.Contains("upass"))return PortalState.Login;
            return PortalState.Unknown;
        }
        public static int Reason(string text){
            var o=Object(text);object v;if(o==null||!o.TryGetValue("msg",out v)||v is bool)return -1;
            int n;return int.TryParse(Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture),out n)&&n>=0&&n<=999?n:-1;
        }
        public static bool FormRejected(string text){
            return Matches(@"<!--\s*Dr\.COM(?:1\.0)?WebLoginID_2\.htm\s*-->",text).Count>0;
        }
        public static bool Rejected(string text){
            if(State(text)!=PortalState.Login||!(Reason(text)==0||Reason(text)==1))return false;
            var o=Object(text);object v;return o!=null&&(!o.TryGetValue("msga",out v)||v==null||v as string=="");
        }
        static string Label(string name){
            var n=name.ToLowerInvariant();if(new[]{"ddddd","username","user","account","userid"}.Contains(n))return "账号";
            if(new[]{"upass","password","passwd","pwd"}.Contains(n))return "密码";
            if(n.Contains("email"))return "邮箱";if(n.Contains("service")||n.Contains("isp"))return "运营商";return name;
        }
        public static ParsedPage CampusPage() {
            return new ParsedPage { Recipe = new Recipe {
                Kind = "campus", Action = Campus + "drcom/login",
                Fields = new List<LoginField> {
                    new LoginField { Id = "DDDDD", Label = "校园网账号" },
                    new LoginField { Id = "upass", Label = "密码", Secret = true }
                }
            }};
        }
        public static ParsedPage Parse(string html,Uri url){
            if(!Allowed(url))throw new SafeError("请使用 HTTPS 登录页或局域网认证地址");
            var clean=Regex.Replace(html,@"<!--[\s\S]*?-->","");
            if(url.GetLeftPart(UriPartial.Authority)==Campus.TrimEnd('/')&&Matches("src\\s*=\\s*['\"][^'\"]*a41\\.js",clean).Count>0&&clean.Contains("DDDDD")&&clean.Contains("upass"))
                return CampusPage();
            if(clean.IndexOf("captcha",StringComparison.OrdinalIgnoreCase)>=0||clean.Contains("验证码"))throw new SafeError("这个网络需要验证码，暂不能自动登录");
            foreach(Match m in Matches(@"<form\b([^>]*)>(.*?)</form\s*>",clean)){
                var a=Attr(m.Groups[1].Value);Uri action;
                if(!Get(a,"method").Equals("post",StringComparison.OrdinalIgnoreCase)||a.ContainsKey("onsubmit")||!new[]{"","application/x-www-form-urlencoded"}.Contains(Get(a,"enctype").ToLowerInvariant())||!Uri.TryCreate(url,Get(a,"action"),out action)||!Allowed(action)||!SameOrigin(url,action))continue;
                var p=new ParsedPage{Recipe=new Recipe{Action=action.AbsoluteUri,Charset=clean.IndexOf("gb2312",StringComparison.OrdinalIgnoreCase)>=0?"GB18030":"UTF-8"}};bool invalid=false;
                foreach(Match input in Matches(@"<input\b([^>]*)>",m.Groups[2].Value)){
                    var x=Attr(input.Groups[1].Value);string name=Get(x,"name"),type=Get(x,"type","text").ToLowerInvariant();if(name.Length==0)continue;
                    if(new[]{"submit","button","reset"}.Contains(type))continue;
                    if(type=="hidden"){p.Hidden[name]=Get(x,"value");continue;}
                    if(!new[]{"text","password","email","tel","number"}.Contains(type)){invalid=true;continue;}
                    string label=Get(x,"placeholder",Get(x,"aria-label",Label(name)));if(label.Length>60)label=label.Substring(0,60);
                    p.Recipe.Fields.Add(new LoginField{Id=name,Label=label,Secret=type=="password"});
                }
                foreach(Match select in Matches(@"<select\b([^>]*)>(.*?)</select\s*>",m.Groups[2].Value)){
                    var x=Attr(select.Groups[1].Value);string name=Get(x,"name");if(name.Length==0)continue;
                    var field=new LoginField{Id=name,Label=Get(x,"aria-label",Label(name))};
                    foreach(Match option in Matches(@"<option\b([^>]*)>(.*?)</option\s*>",select.Groups[2].Value)){
                        var label=WebUtility.HtmlDecode(Regex.Replace(option.Groups[2].Value,"<[^>]+>",""));if(label.Length>60)label=label.Substring(0,60);
                        field.Choices[Get(Attr(option.Groups[1].Value),"value",label)]=label;
                    }
                    if(field.Choices.Count==0||field.Choices.Count>30)invalid=true;p.Recipe.Fields.Add(field);
                }
                if(!invalid&&p.Recipe.Fields.Count>0&&p.Recipe.Fields.Count<=8&&p.Recipe.Fields.Select(x=>x.Id).Distinct().Count()==p.Recipe.Fields.Count&&p.Recipe.Fields.Any(x=>x.Secret)&&m.Groups[2].Value.IndexOf("<textarea",StringComparison.OrdinalIgnoreCase)<0)return p;
            }
            throw new SafeError("暂未识别此登录页。验证码、短信和复杂页面需要单独适配。");
        }
        public static string Encode(string text,Encoding encoding){
            var b=new StringBuilder();foreach(byte v in encoding.GetBytes(text??"")){
                if(v>=65&&v<=90||v>=97&&v<=122||v>=48&&v<=57||v==45||v==46||v==95||v==126)b.Append((char)v);
                else if(v==32)b.Append('+');else b.Append('%').Append(v.ToString("X2"));
            }return b.ToString();
        }
        public static byte[] Body(Dictionary<string,string> values,string charset){var e=Encoding.GetEncoding(charset);return Encoding.ASCII.GetBytes(string.Join("&",values.Select(x=>Encode(x.Key,e)+"="+Encode(x.Value,e))));}
        public static Uri CampusLogin(string account,string password){
            // The gateway requires callback first. Never log this URL or send it to a shell.
            return new Uri(Campus+"drcom/login?callback=cg&DDDDD="+Encode(account,Encoding.UTF8)+"&upass="+Encode(password,Encoding.UTF8)+"&0MKKey=123456&R1=0&R3=0&R6=1&para=00&v6ip=");
        }
    }
}
