using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal static class FlightUpdate {
 internal const string ManifestName="flight-update.txt", SignatureName="flight-update.sig", ExeName="Oppressor-Flight-Setup.exe";
 const string PublicKey="<RSAKeyValue><Modulus>wPAaUKgKoOEZ1mSkh7ZKhWqpEAw6ysbBtwwAmgQSbAjjFr84Sm9zclJVtN2OLV2lVJsdm2zyz1chwmLaJfwUShOPTyOkOpcwyOysE4gHMsuRF1a3o0/G9NIeYLjNla6Oa/SXeKHjiQgVqyw5tKfBbbRaoO93dUWlMRsQHDOVSj/peoHS2ZhwZVM0vCzoEKadCZoC6nV4U3uC6P5dPWacZBYrJSh4nxf0ocOTT1+9teyZQJwP7P3x9sfoclQLfECe7nXDMCCO0YgXRK3XIGlrR2NwVPvwXiKgWkY+eQwd4EJGUOAfRgAj7XkqibyjawIdDGmhYtFUOJF8zh0AKOjLb6pPwBQqfcQgAdgGCjtRmljTkcpJYrdb3W9znTrhmhbpyDYQPI9uRVtBv3+SUOkupowv3pX3J0A0D1mhgkHKefbOYPoJRtEuD1190VPGn6vHpknz277kCCY5II50dhVt9Oc6HzZyqnUZE6CBMssHVgAk3CZxKRUnWCk2CjcdpWI5</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
 const int Limit=64*1024*1024;
 internal sealed class Release {
   public readonly Version Version;
   public readonly long Length;
   public readonly string Hash;
   internal Release(Version version,long length,string hash){Version=version;Length=length;Hash=hash;}
 }
 internal static Release ReadRelease(byte[] data,byte[] sig){
   if(data.Length>2048||sig.Length!=384)throw new Exception("The update metadata is incomplete or invalid.");
   using(var rsa=new RSACryptoServiceProvider(new CspParameters(24))){
     rsa.PersistKeyInCsp=false;rsa.FromXmlString(PublicKey);
     if(!rsa.VerifyData(data,CryptoConfig.MapNameToOID("SHA256"),sig))
       throw new Exception("The update publisher signature didn't verify. Nothing was installed.");
   }
   var m=Regex.Match(Encoding.ASCII.GetString(data),@"\AOPPRESSOR-FLIGHT-UPDATE-V1\nversion=([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})\nbytes=([1-9][0-9]{0,7})\nsha256=([A-F0-9]{64})\n\z");
   Version ver;long bytes;
   if(!m.Success||!Version.TryParse(m.Groups[1].Value,out ver)||ver.ToString(3)!=m.Groups[1].Value||
      !long.TryParse(m.Groups[2].Value,out bytes)||bytes>Limit)
     throw new Exception("The signed release manifest has an unsupported format.");
   return new Release(ver,bytes,m.Groups[3].Value);
 }
 static byte[] Small(Func<string,int,byte[]> read,string path,int max){
   var b=read(path,max);if(b==null||b.Length>max)throw new Exception("The update response was larger than expected.");return b;
 }
 internal static Release Check(Func<string,int,byte[]> read,Version current){
   const string latest="latest/download/";
   var release=ReadRelease(Small(read,latest+ManifestName,2048),Small(read,latest+SignatureName,384));
   return release.Version>current?release:null;
 }
 internal static string SetupName(Version v){return "Oppressor Mk II Setup - Flight Edition "+v.ToString(3)+".exe";}
 static bool Verify(Stream f,Release rel){
   if(f.Length!=rel.Length)return false;
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")==rel.Hash;
 }
 static FileStream ReadFile(string p){
   if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new Exception("Setup won't open an update through a linked file.");
   return new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read);
 }
 internal static string Save(Func<string,int,byte[]> read,Release rel,Version current,string folder){
   if(rel.Version<=current)throw new Exception("Setup won't install an older release.");
   var path=Path.Combine(folder,SetupName(rel.Version));
   if(File.Exists(path)) {
     using(var f=ReadFile(path))if(Verify(f,rel))return path;
     throw new Exception("A different file with this update's name already exists. Move that file and try again.");
   }
   var bytes=Small(read,"download/v"+rel.Version.ToString(3)+"/"+ExeName,(int)rel.Length);
   using(var b=new MemoryStream(bytes))if(!Verify(b,rel))throw new Exception("The downloaded installer did not match the signed release. Nothing was installed.");
   var temp=Path.Combine(folder,".oppressor-download-"+Guid.NewGuid().ToString("N")+".tmp");
   bool created=false;
   try{
     using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
       created=true;f.Write(bytes,0,bytes.Length);f.Flush(true);f.Position=0;
       if(!Verify(f,rel))throw new Exception("The saved installer couldn't be verified.");
     }
     File.Move(temp,path);created=false;return path;
   }finally{if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
 internal static void Launch(string path,Release rel){
   using(var f=ReadFile(path)){
     if(!Verify(f,rel))throw new Exception("The downloaded installer changed before launch.");
     // Windows still handles publisher/safety prompts; no process starts until the user chooses Open update.
     using(var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)})){
       if(process==null)throw new Exception("Windows did not start the new installer.");
     }
   }
 }
 internal static bool SafeHost(Uri u){
   return u!=null&&u.Scheme==Uri.UriSchemeHttps&&u.IsDefaultPort&&u.UserInfo==""&&
     (u.Host=="github.com"||u.Host=="release-assets.githubusercontent.com"||u.Host=="objects.githubusercontent.com");
 }
 internal static byte[] Fetch(Uri releaseRoot,string asset,int max){
   ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;
   var url=new Uri(releaseRoot.AbsoluteUri.TrimEnd('/')+"/"+asset);
   var watch=Stopwatch.StartNew();
   for(int i=0;i<6;i++){
     if(!SafeHost(url))throw new Exception("GitHub redirected to an untrusted update address.");
     if(watch.ElapsedMilliseconds>90000)throw new Exception("The update connection timed out. Try again.");
     var req=(HttpWebRequest)WebRequest.Create(url);
     req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;
     req.UserAgent="Oppressor-Flight-Edition-Setup";req.UseDefaultCredentials=false;
     using(var response=(HttpWebResponse)req.GetResponse()){
       switch((int)response.StatusCode){
         case 301:case 302:case 303:case 307:case 308:
           var loc=response.Headers["Location"];Uri target;
           if(String.IsNullOrEmpty(loc)||!Uri.TryCreate(url,loc,out target))throw new Exception("GitHub returned an invalid download redirect.");
           url=target;continue;
       }
       if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>max)throw new Exception("GitHub did not deliver the expected release asset.");
       using(var stream=response.GetResponseStream())using(var data=new MemoryStream()){
         byte[] buffer=new byte[65536];int n;
         while((n=stream.Read(buffer,0,buffer.Length))!=0){
           if(data.Length+n>max)throw new Exception("The update response was larger than expected.");
           if(watch.ElapsedMilliseconds>90000)throw new Exception("The update download timed out. Try again.");
           data.Write(buffer,0,n);
         }
         return data.ToArray();
       }
     }
   }
   throw new Exception("GitHub returned too many redirects.");
 }
}