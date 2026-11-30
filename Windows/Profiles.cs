using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace LightLink {
    static class Json {
        static DataContractJsonSerializer Codec(Type t) { return new DataContractJsonSerializer(t,new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true,MaxItemsInObjectGraph=32768}); }
        public static byte[] Bytes<T>(T value) { using(var m=new MemoryStream()){Codec(typeof(T)).WriteObject(m,value);return m.ToArray();} }
        public static T Read<T>(byte[] bytes) { using(var m=new MemoryStream(bytes))return (T)Codec(typeof(T)).ReadObject(m); }
        public static T Read<T>(string text) { return Read<T>(Encoding.UTF8.GetBytes(text)); }
    }
    [DataContract] sealed class LoginField {
        [DataMember] public string Id="",Label="";
        [DataMember] public bool Secret;
        [DataMember] public Dictionary<string,string> Choices=new Dictionary<string,string>();
    }
    [DataContract] sealed class Recipe {
        [DataMember] public string Kind="form",Action="",Charset="UTF-8";
        [DataMember] public List<LoginField> Fields=new List<LoginField>();
        public string Fingerprint {get {return Kind+"|"+Action+"|"+Charset+"|"+string.Join(";",Fields.Select(f=>f.Id+":"+f.Secret+":"+string.Join(",",f.Choices.OrderBy(x=>x.Key).Select(x=>x.Key))));}}
    }
    [DataContract] sealed class SavedNetwork {
        [DataMember] public string Id=Guid.NewGuid().ToString("N"),Name="",SsidKey="",Portal="";
        [DataMember] public Recipe Recipe;
        [DataMember] public Dictionary<string,string> Values=new Dictionary<string,string>();
        [DataMember] public bool Enabled=true,Rejected;
        [DataMember] public long RetryAfterUtc;
        [OnDeserializing] void SetDefaults(StreamingContext context) { Enabled = true; }
    }
    [DataContract] sealed class AppData {
        [DataMember] public int Schema = 2;
        [DataMember] public bool Enabled = true;
        [DataMember] public List<SavedNetwork> Networks = new List<SavedNetwork>();
    }
    sealed class SafeError : Exception {
        public SafeError(string message) : base(message) {}
    }
}
