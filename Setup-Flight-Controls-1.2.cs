
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
[assembly: AssemblyFileVersion("1.2.0.0")]
class Setup {
 const string Title="Oppressor Mk II | Flight Edition";
 static readonly Regex Runner=new Regex(@"^(larp|vodka|americas|victory|vesper|cnf[-_]?larp|larpslop|dilih|jaxe|minixs|gimzzy|darner|oceandrive|thanos|kittygasm|aura|sousa|foxhound)[a-z0-9._-]*\.exe$",RegexOptions.IgnoreCase);
 static readonly string[] Dirs={"bin","engine","runtime"};
 static readonly string[] Core={"vise_core.dll","plugins/vise-luau.asi","plugins/vise-vfs.asi","profiles/1.0.2.1.json","xinput1_4.dll"};
 const string SupportVersion="1.2.0"; const string DisplayVersion="1.2";
 // Set to the official project repository when it is published.
 const string OfficialGithubRepo="https://github.com/01010011011000010111011001101001/Oppressor-Mk-II";
 static Uri GithubReleases(string value){
   Uri candidate;
   if(!Uri.TryCreate(value,UriKind.Absolute,out candidate)||candidate.Scheme!="https"||
      !candidate.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase)||!candidate.IsDefaultPort||
      candidate.UserInfo!=""||candidate.Query!=""||candidate.Fragment!="")return null;
   var m=Regex.Match(candidate.AbsolutePath,@"^/([A-Za-z0-9-]+)/([A-Za-z0-9_.-]+)(?:/releases)?/?$");
   if(!m.Success||m.Groups[2].Value=="."||m.Groups[2].Value=="..")return null;
   return new Uri("https://github.com/"+m.Groups[1].Value+"/"+m.Groups[2].Value+"/releases");
 }
 static string WriteFailure(string action,string runner,Exception error){
   var log=new StringBuilder();
   log.AppendLine("Oppressor Mk II | Flight Edition "+SupportVersion);
   log.AppendLine("UTC: "+DateTime.UtcNow.ToString("O"));
   log.AppendLine("Action: "+action);
   log.AppendLine("Runner: "+(runner==null?"(not selected)":Path.GetFileName(runner)));
   log.AppendLine("Runtime: "+Environment.Version+" | 64-bit OS: "+Environment.Is64BitOperatingSystem);
   for(var ex=error;ex!=null;ex=ex.InnerException){
     log.AppendLine(ex.GetType().FullName+" (0x"+ex.HResult.ToString("X8")+")");
     // Keep original paths out of support logs. Win32/I/O messages can include private paths.
     if(ex.GetType()==typeof(Exception)&&!Regex.IsMatch(ex.Message,@"(?:[A-Za-z]:[\\/]|\\\\|(^|\s)/[^/\s]|file:)"))
       log.AppendLine(ex.Message);
     foreach(var frame in new StackTrace(ex,false).GetFrames()??new StackFrame[0]){
       var m=frame.GetMethod();
       if(m!=null&&m.DeclaringType!=null)log.AppendLine("  "+m.DeclaringType.FullName+"."+m.Name);
     }
   }
   if(runner!=null)try{
     string root=Path.GetDirectoryName(Path.GetFullPath(runner));
     foreach(string part in Required.Concat(new[]{"VISE-xinput1_4.dll","vise-vfs.ini","plugins/vise-vfs.ini"})){
       try{
         string f=Under(root,part);
         var info=new FileInfo(f);
         string state=info.Exists?(info.Length==0?"empty":"present ("+info.Length+" bytes)"):"missing";
         if(info.Exists&&info.Length>0&&info.Length<32L*1024*1024&&!part.EndsWith(".ini"))
           state+=" SHA256 "+FileSha(f);
         log.AppendLine(part+": "+state);
       }catch{log.AppendLine(part+": unavailable");}
     }
   }catch{}
   var dirs=new[]{Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Oppressor-Setup-Logs"),
     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Oppressor Mk II","Oppressor-Setup-Logs")};
   foreach(string dir in dirs)try{
     if(!NoLink(dir))continue;
     Directory.CreateDirectory(dir);
     if(!NoLink(dir))continue;
     string output=Under(dir,"setup-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
     using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
     using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(log.ToString());
     return output;
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(Exception ex){if(ex.GetType()!=typeof(Exception))throw;}
   return null;
 }
 class UpdateSheet:Form{
   public UpdateSheet(string title,string state,string body,Color accent,string next,string action,bool confirm,string log){
     Text="Flight Edition Updates";Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
     StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
     AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
     ShowInTaskbar=false;MaximizeBox=false;MinimizeBox=false;
     int foot=log!=null?322:266;
     ClientSize=new Size(484,foot+57);BackColor=Ink;ForeColor=TextColor;Font=Ui;
     LabelAt(this,"F L I G H T   E D I T I O N    /    U P D A T E S",24,20,436,21,8.5f,Pink,true);
     LabelAt(this,title,22,44,440,48,26,TextColor,true);
     AddVersion("CURRENT INSTALLER",DisplayVersion,24,next==null?436:210,Muted);
     if(next!=null)AddVersion("AVAILABLE VERSION",next,248,212,Mint);
     LabelAt(this,state,25,177,434,23,10,accent,true);
     LabelAt(this,body,25,205,432,55,10,Muted);
     if(log!=null){
       LabelAt(this,"SUPPORT LOG",25,267,429,18,8.5f,Pink,true);
       var field=new TextBox{Text=log,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Card,ForeColor=Muted,Font=Ui};
       field.SetBounds(25,291,432,23);Controls.Add(field);
       var open=ButtonAt(this,"Open log folder",24,foot+8,148,33);
       open.Click+=(sender,args)=>{try{Process.Start(new ProcessStartInfo(Path.GetDirectoryName(log)){UseShellExecute=true});}catch{field.Focus();field.SelectAll();}};
     }
     if(confirm){
       var cancel=ButtonAt(this,"Cancel",223,foot+8,105,33);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
     }
     var ok=ButtonAt(this,action,339,foot+8,121,33,true);
     ok.DialogResult=DialogResult.OK;AcceptButton=ok;
     if(!confirm)CancelButton=ok;
     ActiveControl=confirm?(Control)CancelButton:ok;
   }
   void AddVersion(string caption,string number,int x,int width,Color color){
     var card=new SoftCard();card.SetBounds(x,100,width,63);Controls.Add(card);
     LabelAt(card,caption,14,8,width-28,18,8.5f,color,true);
     LabelAt(card,number,13,25,width-26,35,21,TextColor,true);
   }
   [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
   static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
   protected override void OnHandleCreated(EventArgs e){
     base.OnHandleCreated(e);
     try{int dark=1;if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(Handle,19,ref dark,4);}
     catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   }
 }
 static bool ShowUpdateSheet(IWin32Window owner,string title,string state,string body,Color accent,string next=null,string action="Close",bool confirm=false,string log=null){
   using(var sheet=new UpdateSheet(title,state,body,accent,next,action,confirm,log))return sheet.ShowDialog(owner)==DialogResult.OK;
 }
 class PurpleNotice:Form{
   public PurpleNotice(string heading,string body,string button,string log,bool confirm){
     Text=Title;Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
     StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
     AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
     ShowInTaskbar=false;MaximizeBox=false;MinimizeBox=false;
     ClientSize=new Size(618,380);BackColor=Ink;ForeColor=TextColor;Font=Ui;
     LabelAt(this,"FLIGHT EDITION   /   VISE & SETUP",23,18,570,20,9,Pink,true);
     LabelAt(this,heading,21,40,570,43,23,TextColor,true);
     Line(this,22,89,574);
     var message=new TextBox{Multiline=true,ReadOnly=true,TabStop=false,ScrollBars=ScrollBars.Vertical,
       BackColor=Card,ForeColor=TextColor,BorderStyle=BorderStyle.None,Font=new Font(Ui.FontFamily,10),
       Text=body.Replace("\r\n","\n").Replace("\n","\r\n")};
     message.SetBounds(22,106,574,log==null?203:160);Controls.Add(message);
     if(log!=null){
       LabelAt(this,"SUPPORT LOG  /  Share this file with the mod developer",23,275,573,19,9,Pink,true);
       var file=new TextBox{ReadOnly=true,BackColor=Card,ForeColor=Muted,BorderStyle=BorderStyle.None,Text=log};
       file.SetBounds(23,298,573,24);Controls.Add(file);
       var open=ButtonAt(this,"Open log folder",22,333,139,33);
       open.Click+=(s,e)=>{try{Process.Start(new ProcessStartInfo(Path.GetDirectoryName(log)){UseShellExecute=true});}
         catch{file.Focus();file.SelectAll();}};
     }
     if(confirm){var cancel=ButtonAt(this,"Cancel",342,333,116,33);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;}
     var ok=ButtonAt(this,button,470,333,126,33,true);ok.DialogResult=DialogResult.OK;AcceptButton=ok;
     if(confirm)ActiveControl=(Control)CancelButton;else{CancelButton=ok;ActiveControl=ok;}
   }
   [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
   static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
   protected override void OnHandleCreated(EventArgs e){
     base.OnHandleCreated(e);
     try{int dark=1;if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(Handle,19,ref dark,4);}
     catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   }
 }
 static bool ShowNotice(IWin32Window owner,string title,string body,string button,string log=null,bool confirm=false){
   using(var notice=new PurpleNotice(title,body,button,log,confirm))
     return (owner==null?notice.ShowDialog():notice.ShowDialog(owner))==DialogResult.OK;
 }
 static void ShowFailure(IWin32Window owner,string action,string runner,Exception error){
   string path=null;try{path=WriteFailure(action,runner,error);}catch{}
   string suffix=path==null?"\n\nSetup couldn't save a support log. Copy this error and send it to the mod developer.":"\n\nNothing was uploaded. You can share the support log below.";
   ShowNotice(owner,action+" failed",error.Message+suffix,"Close",path);
 }
 class Job { public string Path; public byte[] Data; public Job(string p,byte[] b){Path=p;Data=b;} }
 static bool FileOk(string path) { return File.Exists(path); }
 static bool NoLink(string path) {
   if(!File.Exists(path)&&!Directory.Exists(path))return true;
   return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
 }
 static string Under(string root,string rel) {
   string f=Path.GetFullPath(Path.Combine(root,rel.Replace('/',Path.DirectorySeparatorChar)));
   if(!f.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
     throw new Exception("Setup will not write outside the runner folder.");
   for(string at=f;at!=null;at=Path.GetDirectoryName(at)) {
     if(!NoLink(at))throw new Exception("Setup does not install through links or junctions. Choose the real runner folder.");
     if(String.Equals(at,root,StringComparison.OrdinalIgnoreCase))break;
   }
   return f;
 }
 static bool IsRunner(string f) {
   string n=Path.GetFileName(f);
   return Runner.IsMatch(n)&&!Regex.IsMatch(n,"launcher|setup|install|unins|editor|tools",RegexOptions.IgnoreCase);
 }
 static string FindRunner(string selection) {
   string root=Path.GetFullPath(selection);
   if(File.Exists(root)) {if(!IsRunner(root))throw new Exception("That is not a recognised runner executable.");return root;}
   if(!Directory.Exists(root))throw new Exception("That folder was not found.");
   var local=Directory.GetFiles(root,"*.exe").Where(IsRunner).ToList();
   if(local.Count==0)foreach(string name in Dirs) {
     string candidate=Path.Combine(root,name);
     if(Directory.Exists(candidate)&&NoLink(candidate))local.AddRange(Directory.GetFiles(candidate,"*.exe").Where(IsRunner));
   }
   if(local.Count==0)throw new Exception("No compatible runner executable was found. Pick the folder containing larp.exe or your other supported runner. Do not select the large GTA data folder.");
   if(local.Count>1)throw new Exception("More than one runner was found. Select its bin folder, or pass the exact runner executable to setup.");
   return local[0];
 }
 static void Closed(string exe) {
   string n=Path.GetFileNameWithoutExtension(exe);
   if(Process.GetProcessesByName(n).Length>0||Process.GetProcessesByName("game_scarlett_master").Length>0)
     throw new Exception("The runner or GTA is still open. Close it, then run setup again.");
 }
 static string SHA(byte[] data) {
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
 }
 static Dictionary<string,byte[]> Payload() {
   var dict=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
   using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
     foreach(var entry in zip.Entries) {
       if(entry.Name.Length==0)continue;
       string n=entry.FullName.Replace('\\','/');
       if(n.StartsWith("/")||n.Contains(":")||n.Split('/').Any(x=>x==".."||x==""))
         throw new Exception("Invalid setup payload path.");
       using(var r=entry.Open())using(var m=new MemoryStream()) {r.CopyTo(m);dict.Add(n,m.ToArray());}
     }
   }
   var lines=Encoding.ASCII.GetString(dict["payload.sha256"]).Split('\n');
   int validated=0;
   foreach(string line in lines) {
     var m=Regex.Match(line.TrimEnd('\r'),@"^([A-Fa-f0-9]{64})  (.+)$");
     if(!m.Success)continue;
     string n=m.Groups[2].Value;
     if(!dict.ContainsKey(n)||!String.Equals(SHA(dict[n]),m.Groups[1].Value,StringComparison.OrdinalIgnoreCase))
       throw new Exception("The installer payload failed its integrity check.");
     validated++;
   }
   if(validated!=dict.Count-1)throw new Exception("The installer payload is incomplete.");
   dict.Remove("payload.sha256");return dict;
 }
 static void Queue(List<Job> jobs,string dest,byte[] data) {
   if(Directory.Exists(dest))throw new Exception("A folder already exists where setup needs to place "+Path.GetFileName(dest)+".");
   if(File.Exists(dest)){
     if(SHA(File.ReadAllBytes(dest))!=SHA(data))throw new Exception("A different "+Path.GetFileName(dest)+" is already installed. Nothing was replaced; use a clean runner or remove the competing mod first.");
     return;
   }
   jobs.Add(new Job(dest,data));
 }
 static string GetKey(string text,string name) {
   var m=Regex.Match(text,@"(?im)^\s*"+Regex.Escape(name)+@"\s*=\s*([^#;\r\n]+)");
   return m.Success?m.Groups[1].Value.Trim().Trim('"'):"";
 }
 static bool Disabled(string val) {
   return val=="0"||String.Equals(val,"false",StringComparison.OrdinalIgnoreCase)||String.Equals(val,"off",StringComparison.OrdinalIgnoreCase);
 }
 static string InstalledStreamPath(string root,string config) {
   if(Disabled(GetKey(config,"enable_stream_overrides")))
     throw new Exception("VISE stream overrides are turned off in this runner. Enable Stream Overrides in VISE, close the runner, and run setup again.");
   string dir=GetKey(config,"stream_dir");
   if(String.IsNullOrWhiteSpace(dir)) return Under(root,"mods/stream");
   if(Path.IsPathRooted(dir)) {
     string full=Path.GetFullPath(dir);
     if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
       throw new Exception("This runner uses a shared stream folder outside the runner. Setup will not change that shared folder.");
     dir=full.Substring(root.Length+1);
   }
   return Under(root,dir);
 }
 static readonly string[] Required=Core.Concat(new[]{"ViceHook.dll","profiles/natives.1.0.2.1.json"}).ToArray();
 const string StockInput="EACBE81A0D2FBDAD1751D683EC79DC0D2B58F741E6A4036FA9018C892A70C688";
 static bool ExistsNonempty(string p){return File.Exists(p)&&new FileInfo(p).Length>0;}
 static bool AnyVise(string r,Dictionary<string,byte[]> d){
   string input=Under(r,"xinput1_4.dll");
   return Required.Where(x=>x!="xinput1_4.dll").Concat(ExtraVise).Concat(new[]{"VISE-xinput1_4.dll"}).Any(x=>File.Exists(Under(r,x)))||
     (ExistsNonempty(input)&&FileSha(input)==SHA(d["runtime/xinput1_4.dll"]));
 }
 static bool Parked(string r,string exe,Dictionary<string,byte[]> d){
   string p=Under(r,"VISE-xinput1_4.dll"),i=Under(r,"xinput1_4.dll");
   return Path.GetFileName(exe).Equals("vodka.exe",StringComparison.OrdinalIgnoreCase)&&ExistsNonempty(p)&&ExistsNonempty(i)&&
     FileSha(p)==SHA(d["runtime/xinput1_4.dll"])&&FileSha(i)==StockInput;
 }
 static bool FullVise(string r,string exe,Dictionary<string,byte[]> d){
   return Required.All(x=>ExistsNonempty(Under(r,x)))&&!Parked(r,exe,d);
 }
 static string RepairVise(string selected,bool test,IWin32Window owner){
   string exe=FindRunner(selected),r=Path.GetDirectoryName(exe);
   if(!NoLink(exe))throw new Exception("Select the real runner executable, not a link.");
   Closed(exe);
   var d=Payload();bool parked=Parked(r,exe,d);
   if(!AnyVise(r,d))throw new Exception("No partial VISE installation was found. Use Install instead.");
   if(FullVise(r,exe,d))return "VISE is already complete. Nothing changed.";
   var jobs=new List<Job>();
   foreach(string x in Required){
     string p=Under(r,x);
     if(!File.Exists(p)){Queue(jobs,p,d["runtime/"+x]);continue;}
     if(x=="xinput1_4.dll"&&parked)continue;
     if(!ExistsNonempty(p)||(!x.EndsWith(".json")&&FileSha(p)!=SHA(d["runtime/"+x])))
       throw new Exception("An empty or different "+x+" already exists. Setup won't overwrite it or mix versions. Repair it using the original VISE package.");
   }
   foreach(string x in new[]{"vise.ini","licenses/Luau.txt","licenses/vicehook.txt","licenses/VISE.txt"})
     if(!File.Exists(Under(r,x)))Queue(jobs,Under(r,x),d["runtime/"+x]);
   string cfg=Under(r,"vise-vfs.ini");
   if(!File.Exists(cfg)&&!File.Exists(Under(r,"plugins/vise-vfs.ini")))Queue(jobs,cfg,
     Encoding.UTF8.GetBytes("[vfs]\r\nenabled = false\r\nallow_rpf_overrides = false\r\nenable_stream_overrides = true\r\nstream_dir = mods/stream\r\nlog_first_hits = true\r\n"));
   string list=String.Join("\n",jobs.Select(j=>j.Path.Substring(r.Length+1)));
   if(!test&&!ShowNotice(owner,"Repair VISE","Repair VISE in:\n"+r+"\n\nMissing files to restore:\n"+(list==""?"(none)":list)+
     (parked?"\n\nActivate the matching VISE input loader. The original xinput1_4.dll will be backed up.":"")+
     "\n\nExisting settings, other mods and GTA game files are not changed.","Repair VISE",null,true))return null;
   var written=new List<Job>();
   string token=Guid.NewGuid().ToString("N"),backup=null,temp=null,input=Under(r,"xinput1_4.dll"),proxyHash=SHA(d["runtime/xinput1_4.dll"]);
   bool swapped=false;
   try{
     Closed(exe);
     foreach(var j in jobs){
       Directory.CreateDirectory(Path.GetDirectoryName(j.Path));
       using(var f=new FileStream(j.Path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){written.Add(j);f.Write(j.Data,0,j.Data.Length);}
       if(FileSha(j.Path)!=SHA(j.Data))throw new Exception("A restored file did not verify.");
     }
     if(parked){
       Closed(exe);
       if(!Parked(r,exe,d))throw new Exception("The input loader changed while Setup was open.");
       temp=Under(r,".vise-repair-"+token+".tmp");
       backup=Under(r,"xinput1_4.dll.before-vise-repair-"+token+".bak");
       byte[] b=d["runtime/xinput1_4.dll"];
       using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(b,0,b.Length);
       File.Replace(temp,input,backup);swapped=true;
       if(FileSha(input)!=proxyHash||FileSha(backup)!=StockInput)throw new Exception("Input loader backup verification failed.");
     }
     if(!FullVise(r,exe,d))throw new Exception("VISE still has missing components.");
   }catch{
     if(swapped&&ExistsNonempty(input)&&ExistsNonempty(backup)&&FileSha(input)==proxyHash&&FileSha(backup)==StockInput)
       File.Replace(backup,input,null);
     foreach(var j in written)if(File.Exists(j.Path)&&FileSha(j.Path)==SHA(j.Data))File.Delete(j.Path);
     throw;
   }finally{if(temp!=null&&File.Exists(temp))File.Delete(temp);}
   return "VISE repaired. "+jobs.Count+" missing file(s) restored.\n"+(backup==null?"":"Original input backed up as "+Path.GetFileName(backup)+".\n")+"\nYou can now continue with Install.";
 }
 static string Install(string selected,bool test,Bindings controls) {
   string exe=FindRunner(selected);
   string root=Path.GetDirectoryName(exe);
   if(!NoLink(exe))throw new Exception("Select the real runner executable, not a link.");
   Closed(exe);
   foreach(var location in new[]{root,Path.GetDirectoryName(root)}) {
     if(location==null)continue;
     if(File.Exists(Path.Combine(location,@"mods\Oppressor-Native-Preview.dll"))||File.Exists(Path.Combine(location,@"mods\Oppressor-Native-Preview-Bridge.ini")))
       throw new Exception("The older Vodka bridge is already in this runner. Keep that install, or test the VISE edition in a separate runner folder. Do not mix them.");
   }
   var data=Payload();
   controls.Validate();
   string key=controls.KeyName(0);
   byte[] configured=controls.Render();
   string scriptPath=Under(root,"scripts/native_oppressor.luau");
   var existing=ReadReceipts(exe,data);
   if(existing.ForeignScript)throw new Exception("An unknown or edited Oppressor script already exists. Setup won't replace it.");
   string previousScriptHash=null;
   if(File.Exists(scriptPath)&&FileSha(scriptPath)!=SHA(configured)){
     if(!existing.Mod.TryGetValue(scriptPath,out previousScriptHash)||FileSha(scriptPath)!=previousScriptHash)
       throw new Exception("The existing Oppressor script could not be verified.");
   }
   data["mod/scripts/native_oppressor.luau"]=configured;
   bool anyVise=AnyVise(root,data);
   bool fullVise=FullVise(root,exe,data);
   if(anyVise&&!fullVise)throw new Exception("This runner has an incomplete VISE installation. Repair VISE in this runner, then try setup again.");
   string rootCfg=Under(root,"vise-vfs.ini"),pluginCfg=Under(root,"plugins/vise-vfs.ini");
   if(File.Exists(rootCfg)&&File.Exists(pluginCfg))throw new Exception("Two VFS configs were found. Setup cannot tell which one this runner uses. Keep the correct config and try again.");
   string configPath=File.Exists(rootCfg)?rootCfg:pluginCfg;
   bool hasConfig=File.Exists(configPath);
   string config=hasConfig?File.ReadAllText(configPath):"";
   string streamRoot=InstalledStreamPath(root,config);
   var jobs=new List<Job>();
   foreach(var kv in data.Where(x=>x.Key.StartsWith("mod/"))) {
     string rel=kv.Key.Substring(4), dest;
     if (rel.StartsWith("mods/stream/")) {
       string leaf=Path.GetFileName(rel);
       dest=Under(root,Path.Combine(streamRoot.Substring(root.Length+1),"Oppressor-Mk-II",leaf));
       foreach(var checkDir in new[]{streamRoot,Under(root,Path.Combine(streamRoot.Substring(root.Length+1),"addon"))})
         if(File.Exists(Path.Combine(checkDir,leaf)))throw new Exception("A competing stream file already uses "+leaf+". Setup stopped without replacing it.");
     } else dest=Under(root,rel);
     if(previousScriptHash==null||!String.Equals(dest,scriptPath,StringComparison.OrdinalIgnoreCase))Queue(jobs,dest,kv.Value);
   }
   if(!hasConfig&&!anyVise)Queue(jobs,rootCfg,Encoding.UTF8.GetBytes("[vfs]\r\nenabled = false\r\nallow_rpf_overrides = false\r\nenable_stream_overrides = true\r\nstream_dir = mods/stream\r\nlog_first_hits = true\r\n"));
   string original=Under(root,"xinput1_4.dll");
   byte[] proxy=data["runtime/xinput1_4.dll"];
   bool replaceProxy=!anyVise&&File.Exists(original)&&SHA(File.ReadAllBytes(original))!=SHA(proxy);
   bool newProxy=!anyVise&&!File.Exists(original);
   foreach(var kv in data.Where(x=>x.Key.StartsWith("runtime/")&&!x.Key.EndsWith("/xinput1_4.dll")))
     if(!anyVise)Queue(jobs,Under(root,kv.Key.Substring(8)),kv.Value);
   if(newProxy)Queue(jobs,original,proxy);
   if(!test) {
     string prompt=(previousScriptHash==null?"Install into:":"Save controls in:")+"\n"+root+"\n\n"+(anyVise?"Use your existing VISE installation.":"Add official VISE 0.7.1 (Luau and VFS).")+
       (replaceProxy?"\nThe runner's existing input DLL will be backed up before installing VISE.":"")+"\n\nNo GTA game archives will change.";
     if(MessageBox.Show(prompt,Title,MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return null;
   }
   if(jobs.Count==0&&!replaceProxy&&previousScriptHash==null)return "Already installed for "+Path.GetFileName(exe)+". Spawn key: "+key+".";
   string backup=null,temp=null,oldScript=null,newScript=null;
   string originalHash=replaceProxy?SHA(File.ReadAllBytes(original)):null;
   var written=new List<Job>();
   try {
     Closed(exe);
     foreach(var j in jobs) {
       Directory.CreateDirectory(Path.GetDirectoryName(j.Path));
       using(var f=new FileStream(j.Path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
         written.Add(j);f.Write(j.Data,0,j.Data.Length);
       }
       if(SHA(File.ReadAllBytes(j.Path))!=SHA(j.Data))throw new Exception("A file did not verify after writing.");
     }
     if(replaceProxy) {
       Closed(exe);
       if(SHA(File.ReadAllBytes(original))!=originalHash)throw new Exception("Runner input file changed during setup.");
       string tag=Guid.NewGuid().ToString("N");
       backup=Under(root,"xinput1_4.dll.before-oppressor-"+tag+".bak");
       temp=Under(root,".oppressor-"+tag+".tmp");
       File.WriteAllBytes(temp,proxy);
       File.Replace(temp,original,backup);
       if(SHA(File.ReadAllBytes(original))!=SHA(proxy)||SHA(File.ReadAllBytes(backup))!=originalHash)
         throw new Exception("Runner input backup verification failed.");
     }
     if(previousScriptHash!=null){
       Closed(exe);
       if(FileSha(scriptPath)!=previousScriptHash)throw new Exception("Controls changed while setup was open.");
       string token=Guid.NewGuid().ToString("N");
       oldScript=Under(root,(existing.Manual?"native_oppressor.luau.before-setup-":".oppressor-controls-prev-")+token+".bak");
       newScript=Under(root,".oppressor-controls-next-"+token+".tmp");
       using(var f=new FileStream(newScript,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(configured,0,configured.Length);
       File.Replace(newScript,scriptPath,oldScript);
       if(FileSha(scriptPath)!=SHA(configured)||FileSha(oldScript)!=previousScriptHash)throw new Exception("Control update verification failed.");
     }
     var receipt=new StringBuilder();
     receipt.AppendLine("Oppressor Mk II Setup receipt");receipt.AppendLine("Runner: "+exe);
     receipt.AppendLine("Used existing VISE: "+anyVise);receipt.AppendLine("Spawn key: "+key);receipt.AppendLine("Original input backup: "+(backup??"(not replaced)"));
     if(backup!=null)receipt.AppendLine("Original input SHA256: "+originalHash);
     if(previousScriptHash!=null)receipt.AppendLine(SHA(configured)+"  scripts/native_oppressor.luau"); 
     foreach(var j in written)receipt.AppendLine(SHA(j.Data)+"  "+j.Path.Substring(root.Length+1));
     File.WriteAllText(Under(root,"Oppressor-Install-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,5)+".txt"),receipt.ToString());
   } catch {
     if(backup!=null&&File.Exists(backup)&&File.Exists(original)&&SHA(File.ReadAllBytes(original))==SHA(proxy)&&SHA(File.ReadAllBytes(backup))==originalHash)
       File.Copy(backup,original,true);
     if(oldScript!=null&&File.Exists(oldScript)&&File.Exists(scriptPath)&&FileSha(scriptPath)==SHA(configured)&&FileSha(oldScript)==previousScriptHash)File.Replace(oldScript,scriptPath,null);
     foreach(var j in written)if(File.Exists(j.Path)&&SHA(File.ReadAllBytes(j.Path))==SHA(j.Data))File.Delete(j.Path);
     throw;
   } finally {
     if(temp!=null&&File.Exists(temp))File.Delete(temp);
     if(newScript!=null&&File.Exists(newScript))File.Delete(newScript);
   }
   if(!existing.Manual&&oldScript!=null&&File.Exists(oldScript)){try{File.Delete(oldScript);}catch(IOException){}catch(UnauthorizedAccessException){}}
   return (previousScriptHash==null?"Installed for ":"Controls saved for ")+Path.GetFileName(exe)+".\n\nStart your runner normally, enter Story Mode, and press "+key+" on foot to spawn the bike.\n\nClient-side only. Controller spawn: "+controls.PadName(0)+".";
 }

 static void LookForRunners(string folder,bool recurse,HashSet<string> found,ref int budget,int depth) {
   if(budget--<=0||!Directory.Exists(folder)||!NoLink(folder))return;
   try{
     foreach(var f in Directory.GetFiles(folder,"*.exe"))if(IsRunner(f)&&NoLink(f))found.Add(f);
     if(depth<=0)return;
     foreach(var sub in Directory.GetDirectories(folder)) {
       string n=Path.GetFileName(sub);
       if(Dirs.Contains(n,StringComparer.OrdinalIgnoreCase)||Regex.IsMatch(n,@"^customrunners|^runners$|^installed$|^versions$|^install$|^downloads$|^profiles$|larp|vodka|americas|ignition|victory|vise|vesper|foxhound|darner|gimzzy|minixs|oceandrive",RegexOptions.IgnoreCase)
         ||(recurse&&depth>=3&&n.IndexOf("GTA",StringComparison.OrdinalIgnoreCase)>=0))
         LookForRunners(sub,recurse,found,ref budget,depth-1);
     }
   } catch(UnauthorizedAccessException){} catch(IOException){}
 }
 static List<string> Detect(string extra) {
   var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   int budget=650;
   if(extra!=null)LookForRunners(extra,true,found,ref budget,5);
   else {
     string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
     string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
     var seeds=new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Path.Combine(home,"Downloads"),
       local,Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
       Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),AppDomain.CurrentDomain.BaseDirectory};
     foreach(string dir in seeds.Distinct(StringComparer.OrdinalIgnoreCase))
       if(!String.IsNullOrWhiteSpace(dir))LookForRunners(dir,true,found,ref budget,5);
     foreach(var pr in Process.GetProcesses()){
       try {
         var p=pr.MainModule.FileName;if(IsRunner(p)&&File.Exists(p)&&NoLink(p))found.Add(p);
       } catch{} finally {pr.Dispose();}
     }
   }
   return found.OrderBy(x=>Path.GetFileName(x),StringComparer.OrdinalIgnoreCase).ThenBy(x=>x,StringComparer.OrdinalIgnoreCase).ToList();
 }


 static readonly string[] ControlNames={"Spawn","Next paint color","Previous paint color","Rainbow toggle","Recall / cancel recall","Boost (hold)","Hyper Mode toggle"};
 sealed class Bindings{
   public readonly int[] K={0x21,0xBB,0xBD,0xDB,0x24,0x10,0x55};
   public readonly string[] P={"RT+DPAD_DOWN","","","","","A",""};
   public static readonly Dictionary<string,int> KeyCodes=new Dictionary<string,int>{
     {"Page Up",0x21},{"Page Down",0x22},{"Home",0x24},{"End",0x23},{"Insert",0x2D},
     {"Plus / = (either)",0xBB},{"Minus (either)",0xBD},{"Left bracket [",0xDB},{"Right bracket ]",0xDD},
     {"Numpad +",0x6B},{"Numpad -",0x6D},{"Semicolon",0xBA},{"Apostrophe",0xDE},{"Comma",0xBC},{"Period",0xBE},{"Shift",0x10},
     {"F7",0x76},{"F8",0x77},{"F9",0x78},{"F10",0x79},{"F11",0x7A},{"F12",0x7B}
   };
   public static readonly Dictionary<string,string> PadCodes=new Dictionary<string,string>{
     {"Unassigned",""},{"A / Cross","A"},{"B / Circle","B"},{"X / Square","X"},{"Y / Triangle","Y"},{"RB / R1","RB"},
     {"D-pad Up","DPAD_UP"},{"D-pad Down","DPAD_DOWN"},{"D-pad Left","DPAD_LEFT"},{"D-pad Right","DPAD_RIGHT"},
     {"RT + D-pad Up","RT+DPAD_UP"},{"RT + D-pad Down","RT+DPAD_DOWN"},{"RT + D-pad Left","RT+DPAD_LEFT"},{"RT + D-pad Right","RT+DPAD_RIGHT"},
     {"RB + D-pad Up","RB+DPAD_UP"},{"RB + D-pad Down","RB+DPAD_DOWN"},{"RB + D-pad Left","RB+DPAD_LEFT"},{"RB + D-pad Right","RB+DPAD_RIGHT"}
   };
   static Bindings(){
     foreach(char c in "BCEFGHIKLMNOPRTUVXYZ")KeyCodes.Add(c.ToString(),c);
   }
   public string KeyName(int i){return KeyCodes.First(x=>x.Value==K[i]).Key;}
   public string PadName(int i){return PadCodes.First(x=>x.Value==P[i]).Key;}
   public string Code{get{return string.Join(",",K)+";"+string.Join(",",P);}}
   static bool KeyOverlap(int a,int b){
     return a==b||(a==0xBB&&b==0x6B)||(a==0x6B&&b==0xBB)||(a==0xBD&&b==0x6D)||(a==0x6D&&b==0xBD);
   }
   static bool PadOverlap(string a,string b){
     if(a==""||b=="")return false;
     return a==b||a.Split('+').Contains(b)||b.Split('+').Contains(a);
   }
   public void Validate(){
     for(int i=0;i<K.Length;i++){
       if(!KeyCodes.ContainsValue(K[i])||(K[i]==0x10&&i!=5)||!PadCodes.ContainsValue(P[i]))
         throw new Exception("Choose a supported control for "+ControlNames[i]+".");
       for(int j=0;j<i;j++){
         if(KeyOverlap(K[i],K[j]))throw new Exception("Keyboard conflict: "+ControlNames[j]+" and "+ControlNames[i]+".");
         if(PadOverlap(P[i],P[j]))throw new Exception("Controller conflict: "+ControlNames[j]+" and "+ControlNames[i]+".");
       }
     }
   }
   public static Bindings Parse(string code){
     var b=new Bindings();
     var parts=code.Split(';');
     if(parts.Length!=2)throw new Exception("Invalid control profile.");
     var keys=parts[0].Split(',');var pads=parts[1].Split(',');
     if(keys.Length!=b.K.Length||pads.Length!=b.P.Length)throw new Exception("Invalid control profile.");
     for(int i=0;i<keys.Length;i++){
       if(!int.TryParse(keys[i],out b.K[i]))throw new Exception("Invalid keyboard code.");
       b.P[i]=pads[i];
     }
     b.Validate();return b;
   }
   public static Bindings Installed(string script){
     var s=File.ReadAllText(script);
     var profile=Regex.Match(s,@"(?m)^-- OPPRESSOR_CONTROLS_V1: ([^\r\n]+)");
     if(profile.Success)return Parse(profile.Groups[1].Value);
     var result=new Bindings();
     var legacy=Regex.Match(s,@"local pageUp=vise\.input\.is_key_down\(0x([0-9a-fA-F]{2})\)==true");
     if(legacy.Success)result.K[0]=Convert.ToInt32(legacy.Groups[1].Value,16);
     result.Validate();return result;
   }
   public byte[] Render(){
     Validate();
     using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("controls.luau"))
     using(var reader=new StreamReader(stream,Encoding.UTF8)){
       var template=reader.ReadToEnd();
       if(!template.Contains("__CONTROL_META__")||!template.Contains("__CONTROL_KEYS__")||!template.Contains("__CONTROL_PAD__"))
         throw new Exception("Controls template is incomplete.");
       return Encoding.UTF8.GetBytes(template.Replace("__CONTROL_META__",Code).Replace("__CONTROL_KEYS__",string.Join(",",K))
           .Replace("__CONTROL_PAD__",string.Join(",",P.Select(p=>"\""+p+"\""))));
     }
   }
 }
 static Bindings EditBindings(IWin32Window owner,Bindings draft){
   using(var d=new Form{Text="Oppressor Controls",ClientSize=new Size(762,514),BackColor=Ink,ForeColor=TextColor,Font=Ui,
       AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),StartPosition=FormStartPosition.CenterParent,
       FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false}){
     LabelAt(d,"Flight controls",19,14,720,47,25,TextColor,true);
     LabelAt(d,"Remap keyboard and controller independently. Oppressor checks for overlaps.",21,65,720,28,10,Muted);
     LabelAt(d,"ACTION",21,101,225,25,9,Pink,true);
     LabelAt(d,"KEYBOARD",260,101,224,25,9,Pink,true);
     LabelAt(d,"CONTROLLER",497,101,240,25,9,Pink,true);
     var key=new Picker[ControlNames.Length];var pad=new Picker[ControlNames.Length];
     for(int i=0;i<key.Length;i++){
       int y=130+i*38;
       LabelAt(d,ControlNames[i],21,y+4,225,29,10,TextColor,i==0);
       key[i]=ComboAt(d,260,y,218);pad[i]=ComboAt(d,497,y,243);
       key[i].AccessibleName=ControlNames[i]+" keyboard";pad[i].AccessibleName=ControlNames[i]+" controller";
       key[i].DialogHeading=ControlNames[i]+" / Keyboard";pad[i].DialogHeading=ControlNames[i]+" / Controller";
       key[i].Items.AddRange(Bindings.KeyCodes.Keys.Where(x=>i==5||x!="Shift").Cast<object>().ToArray());
       pad[i].Items.AddRange(Bindings.PadCodes.Keys.Cast<object>().ToArray());

     }
     Action<Bindings> display=b=>{
       for(int i=0;i<key.Length;i++){key[i].SelectedItem=b.KeyName(i);pad[i].SelectedItem=b.PadName(i);}
     };
     display(draft);
     var message=LabelAt(d,"Spawn and recall are for use on foot. Paint, boost and Hyper Mode are for riding.",21,404,720,44,9.2f,Muted);
     var def=ButtonAt(d,"Reset defaults",21,461,148,34);def.Click+=(s,e)=>{display(new Bindings());message.Text="Defaults selected. Click Apply to keep them.";message.ForeColor=Muted;};
     var cancel=ButtonAt(d,"Cancel",506,461,100,34);cancel.DialogResult=DialogResult.Cancel;d.CancelButton=cancel;
     var apply=ButtonAt(d,"Apply",617,461,122,34,true);d.AcceptButton=apply;
     Bindings picked=null;
     apply.Click+=(s,e)=>{
       try{
         var next=new Bindings();
         for(int i=0;i<key.Length;i++){next.K[i]=Bindings.KeyCodes[(string)key[i].SelectedItem];next.P[i]=Bindings.PadCodes[(string)pad[i].SelectedItem];}
         next.Validate();picked=next;d.DialogResult=DialogResult.OK;
       }catch(Exception error){message.Text=error.Message;message.ForeColor=Pink;}
     };
     return d.ShowDialog(owner)==DialogResult.OK?picked:null;
   }
 }
 static readonly string[] ExtraVise={"vise.ini","vise-vfs.ini","plugins/vise-vfs.ini","vise-bundle.json","ViceHook.dll"};
 class ReceiptState {
   public readonly Dictionary<string,string> Mod=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   public readonly Dictionary<string,string> Vise=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   public readonly List<string> Receipts=new List<string>();
   public string Backup,BackupHash;public bool Manual,ForeignScript;
 }
 static bool MatchesShipped(string file,byte[] shipped){
   return File.Exists(file)&&new FileInfo(file).Length==shipped.LongLength&&FileSha(file)==SHA(shipped);
 }
 static IEnumerable<string> ManualStreamRoots(string root){
   yield return Under(root,"mods/stream");
   foreach(string file in new[]{"vise-vfs.ini","plugins/vise-vfs.ini"}){
     string cfg=Under(root,file);
     if(!File.Exists(cfg)||new FileInfo(cfg).Length>65536)continue;
     string dir=GetKey(File.ReadAllText(cfg),"stream_dir");
     if(String.IsNullOrWhiteSpace(dir))continue;
     string resolved=null;
     try{resolved=InstalledStreamPath(root,"stream_dir = "+dir);}catch{}
     if(resolved!=null)yield return resolved;
   }
 }
 static void RecognizeExisting(string root,Dictionary<string,byte[]> data,ReceiptState state){
   const string scriptRel="scripts/native_oppressor.luau";
   string script=Under(root,scriptRel);
   if(!File.Exists(script))return;
   if(new FileInfo(script).Length>1024*1024){state.ForeignScript=true;return;}
   string hash=FileSha(script),recorded;
   if(state.Mod.TryGetValue(script,out recorded)){
     if(hash!=recorded){state.ForeignScript=true;return;}
   }else{
     bool known=hash==SHA(data["mod/"+scriptRel]);
     if(!known)try{
       var parsed=Bindings.Installed(script);
       known=hash==SHA(parsed.Render());
     }catch{}
     if(!known){state.ForeignScript=true;return;}
     state.Mod[script]=hash;state.Manual=true;
   }
   // A verified Oppressor script anchors identification. Never adopt files solely by name.
   foreach(var kv in data.Where(x=>x.Key.StartsWith("mod/scripts/")&&x.Key!="mod/"+scriptRel)){
     string f=Under(root,kv.Key.Substring(4));
     if(!state.Mod.ContainsKey(f)&&MatchesShipped(f,kv.Value))state.Mod[f]=SHA(kv.Value);
   }
   foreach(var dir in ManualStreamRoots(root).Distinct(StringComparer.OrdinalIgnoreCase))
     foreach(var kv in data.Where(x=>x.Key.StartsWith("mod/mods/stream/"))){
       string f=Under(root,Path.Combine(dir.Substring(root.Length+1),"Oppressor-Mk-II",Path.GetFileName(kv.Key)));
       if(!state.Mod.ContainsKey(f)&&MatchesShipped(f,kv.Value))state.Mod[f]=SHA(kv.Value);
     }
 }
 static string FileSha(string p){return SHA(File.ReadAllBytes(p));}
 static ReceiptState ReadReceipts(string exe,Dictionary<string,byte[]> data){
   string root=Path.GetDirectoryName(exe);var state=new ReceiptState();
   var mod=data.Keys.Where(k=>k.StartsWith("mod/scripts/")).Select(k=>k.Substring(4)).ToArray();
   var streamNames=data.Keys.Where(k=>k.StartsWith("mod/mods/stream/")).Select(Path.GetFileName).ToArray();
   var runtime=new HashSet<string>(data.Keys.Where(k=>k.StartsWith("runtime/")).Select(k=>k.Substring(8)),StringComparer.OrdinalIgnoreCase);
   runtime.Add("vise-vfs.ini");
   foreach(string p in Directory.GetFiles(root,"Oppressor-Install-*.txt").OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
     string f=Under(root,Path.GetFileName(p));
     if(new FileInfo(f).Length>48000)continue;
     var lines=File.ReadAllLines(f);
     if(lines.Length<4||lines[0]!="Oppressor Mk II Setup receipt"||!lines.Contains("Runner: "+exe,StringComparer.OrdinalIgnoreCase))continue;
     state.Receipts.Add(f);
     bool created=lines.Contains("Used existing VISE: False");
     foreach(var line in lines){
       var m=Regex.Match(line,@"^([a-fA-F0-9]{64})  (.+)$");
       if(!m.Success)continue;
       string rel=m.Groups[2].Value.Replace('\\','/');
       var parts=rel.Split('/');
       if(rel.Contains(":")||parts.Any(x=>x==""||x=="."||x==".."||x.TrimEnd(' ','.')!=x))continue;
       string file=Under(root,rel),hash=m.Groups[1].Value.ToUpperInvariant();
       if(mod.Contains(rel,StringComparer.OrdinalIgnoreCase)||
          (parts.Length>=2&&String.Equals(parts[parts.Length-2],"Oppressor-Mk-II",StringComparison.OrdinalIgnoreCase)&&streamNames.Contains(parts.Last(),StringComparer.OrdinalIgnoreCase)))
         state.Mod[file]=hash;
       else if(created&&runtime.Contains(rel))state.Vise[file]=hash;
     }
     if(created){
       string line=lines.FirstOrDefault(x=>x.StartsWith("Original input backup: "));
       string b=line==null?"":line.Substring("Original input backup: ".Length);
       if(b.Length>0&&b!="(not replaced)"){
         string name=Path.GetFileName(b);
         if(!Regex.IsMatch(name,@"^xinput1_4\.dll\.before-oppressor-[a-fA-F0-9]{32}\.bak$")||
            !String.Equals(b,Under(root,name),StringComparison.OrdinalIgnoreCase))
           throw new Exception("An input backup in the install record is not safe to use.");
         state.Backup=b;
         var digest=lines.FirstOrDefault(x=>Regex.IsMatch(x,@"^Original input SHA256: [A-Fa-f0-9]{64}$"));
         state.BackupHash=digest==null?null:digest.Substring("Original input SHA256: ".Length).ToUpperInvariant();
         state.Vise[Under(root,"xinput1_4.dll")]=SHA(data["runtime/xinput1_4.dll"]);
       }else if(state.Vise.ContainsKey(Under(root,"xinput1_4.dll"))&&!File.Exists(state.Backup)){
         state.Backup=null;state.BackupHash=null;
       }
     }
   }
   RecognizeExisting(root,data,state);
   return state;
 }
 static IEnumerable<string> SafeFiles(string root,string dir){
   if(!Directory.Exists(dir))yield break;
   if(!NoLink(dir))throw new Exception("A linked mod folder may use VISE. Leave VISE installed.");
   foreach(string f in Directory.GetFiles(dir)){if(!NoLink(f))throw new Exception("A linked mod may use VISE.");yield return f;}
   foreach(string child in Directory.GetDirectories(dir))foreach(string f in SafeFiles(root,child))yield return f;
 }
 static string NoSharedUse(string root,ReceiptState state){
   if(!state.Vise.Keys.Any(File.Exists))return "VISE was not installed by this setup, or has already been removed.";
   if(File.Exists(Under(root,"xinput1_4.dll"))&&!state.Vise.ContainsKey(Under(root,"xinput1_4.dll")))
     return "The existing input loader is shared or was not installed by this setup.";
   foreach(string f in Core.Concat(ExtraVise)){
     string p=Under(root,f);
     if(File.Exists(p)&&!state.Vise.ContainsKey(p))return "An existing or separately installed VISE component was found.";
   }
   if(state.Backup!=null&&(!File.Exists(state.Backup)||(state.BackupHash!=null&&FileSha(state.Backup)!=state.BackupHash)))return "The original input DLL backup is missing or changed.";
   var cfg=Under(root,"vise-vfs.ini");
   var cfgPlugin=Under(root,"plugins/vise-vfs.ini");
   var dirs=new List<string>{Under(root,"scripts"),Under(root,"plugins"),Under(root,"mods")};
   var cfgPath=File.Exists(cfg)?cfg:cfgPlugin;
   if(File.Exists(cfgPath))dirs.Add(InstalledStreamPath(root,File.ReadAllText(cfgPath)));
   var unknown=new List<string>();
   foreach(string dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))foreach(string f in SafeFiles(root,dir))
     if(!state.Mod.ContainsKey(f)&&!state.Vise.ContainsKey(f)&&
        Regex.IsMatch(f,@"\.(asi|dll|lua|luau|json|ini|rpf|z[a-z0-9]{2})$",RegexOptions.IgnoreCase))unknown.Add(f);
   foreach(string f in Directory.GetFiles(root))
     if(Regex.IsMatch(f,@"\.(asi|luau|lua)$",RegexOptions.IgnoreCase)&&!state.Vise.ContainsKey(f))unknown.Add(f);
   if(unknown.Count>0)return "Other mods or plugins may use VISE ("+Path.GetFileName(unknown[0])+").";
   foreach(var kv in state.Vise)
     if(File.Exists(kv.Key)&&FileSha(kv.Key)!=kv.Value)return "A VISE file has changed: "+Path.GetFileName(kv.Key)+".";
   return null;
 }
 static string Uninstall(string selected,bool withVise,bool test){
   string exe=FindRunner(selected),root=Path.GetDirectoryName(exe);
   Closed(exe);
   var state=ReadReceipts(exe,Payload());
   if(state.ForeignScript)throw new Exception("An unknown or edited Oppressor script is present. Nothing was removed.");
   if(state.Receipts.Count==0&&!state.Manual)throw new Exception("No verified Oppressor installation was found for this runner.");
   if(withVise){
     string reason=NoSharedUse(root,state);
     if(reason!=null)throw new Exception(reason+" Choose Oppressor only.");
   }
   var candidates=new Dictionary<string,string>(state.Mod,StringComparer.OrdinalIgnoreCase);
   if(withVise)foreach(var kv in state.Vise)candidates.Add(kv.Key,kv.Value);
   var move=candidates.Where(x=>File.Exists(x.Key)).ToList();
   if(move.Count==0)throw new Exception("No installed files for that uninstall option were found.");
   foreach(var kv in move)if(FileSha(kv.Key)!=kv.Value)
     throw new Exception("This file changed after setup: "+Path.GetFileName(kv.Key)+". Nothing removed.");
   if(!test&&MessageBox.Show("Remove from:\r\n"+root+"\r\n\r\n"+
       (withVise?"Oppressor and the VISE files added by this setup.":state.Manual?"Verified Oppressor files from the existing install only. VISE stays installed.":"Oppressor only. VISE stays installed.")+
       "\r\n\r\nThe files will be archived so you can recover them.",Title,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return null;
   Closed(exe);
   string archive=Under(root,"Oppressor-Uninstall-Archive/"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
   string input=Under(root,"xinput1_4.dll");
   bool restored=false;string inputDigest=null;
   var done=new List<KeyValuePair<string,string>>();
   Action<string> archiveFile=from=>{
     string to=Under(root,archive.Substring(root.Length+1)+"/"+from.Substring(root.Length+1));
     Directory.CreateDirectory(Path.GetDirectoryName(to));
     File.Move(from,to);
     done.Add(new KeyValuePair<string,string>(from,to));
   };
   try{
     foreach(var kv in move){
       if(FileSha(kv.Key)!=kv.Value)throw new Exception("A file changed during uninstall. Rolling back.");
       archiveFile(kv.Key);
     }
     if(withVise&&state.Backup!=null){
       inputDigest=FileSha(state.Backup);
       if(state.BackupHash!=null&&inputDigest!=state.BackupHash)throw new Exception("The original input backup changed.");
       File.Copy(state.Backup,input,false);restored=true;
       if(FileSha(input)!=inputDigest)throw new Exception("Could not verify the original input DLL.");
       archiveFile(state.Backup);
     }
     if(withVise)foreach(string f in state.Receipts)archiveFile(f);
     foreach(var kv in done)if(!File.Exists(kv.Value)||(!String.Equals(input,kv.Key,StringComparison.OrdinalIgnoreCase)&&File.Exists(kv.Key)))
       throw new Exception("The uninstall could not be verified.");
   }catch{
     if(restored&&File.Exists(input)&&FileSha(input)==inputDigest)File.Delete(input);
     foreach(var pair in done.AsEnumerable().Reverse())if(File.Exists(pair.Value))File.Move(pair.Value,pair.Key);
     throw;
   }
   return (withVise?"Oppressor and setup-owned VISE removed.":"Oppressor removed. VISE left untouched.")+
     (restored?"\r\nOriginal input DLL restored.":"")+"\r\n\r\nFiles archived in:\r\n"+archive;
 }

 static readonly Color Ink=Color.FromArgb(16,13,26), Card=Color.FromArgb(27,21,42), Edge=Color.FromArgb(68,50,93),
   TextColor=Color.FromArgb(247,240,255), Muted=Color.FromArgb(190,178,208), Pink=Color.FromArgb(255,135,231),
   Violet=Color.FromArgb(115,61,204), Mint=Color.FromArgb(115,236,196);
 static readonly Font Ui=new Font("Segoe UI",10);
 static Label LabelAt(Control parent,string text,int x,int y,int w,int h,float size,Color c,bool bold=false){
   var l=new Label{Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=c,BackColor=Color.Transparent,AutoEllipsis=true};
   l.SetBounds(x,y,w,h);parent.Controls.Add(l);return l;
 }
 static readonly Color SoftTop=Color.FromArgb(28,22,42),SoftBase=Color.FromArgb(19,15,30);
 static GraphicsPath Rounded(RectangleF bounds,float radius){
   var p=new GraphicsPath();
   float d=Math.Min(radius*2,Math.Min(bounds.Width,bounds.Height));
   p.AddArc(bounds.Left,bounds.Top,d,d,180,90);
   p.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
   p.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
   p.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);
   p.CloseFigure();return p;
 }
 static void SoftFill(Graphics g,Rectangle r,Color top,Color bottom,float radius){
   if(r.Width<=1||r.Height<=1)return;
   var before=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var path=Rounded(new RectangleF(r.X,r.Y,r.Width,r.Height),radius*g.DpiX/96f))
   using(var brush=new LinearGradientBrush(r,top,bottom,LinearGradientMode.Vertical))g.FillPath(brush,path);
   g.SmoothingMode=before;
 }
 class SoftCard:Panel{
   public SoftCard(){DoubleBuffered=true;BackColor=Ink;}
   protected override void OnPaintBackground(PaintEventArgs e){
     e.Graphics.Clear(Parent==null?Ink:Parent.BackColor);
     SoftFill(e.Graphics,ClientRectangle,SoftTop,SoftBase,14);
   }
 }
 class SoftButton:Button{
   public bool Primary,IconOnly;
   public Action<Graphics> Glyph;
   bool hovering,pressed;
   public SoftButton(){DoubleBuffered=true;}
   protected override void OnMouseEnter(EventArgs e){hovering=true;base.OnMouseEnter(e);Invalidate();}
   protected override void OnMouseLeave(EventArgs e){hovering=false;pressed=false;base.OnMouseLeave(e);Invalidate();}
   protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left)pressed=true;base.OnMouseDown(e);Invalidate();}
   protected override void OnMouseUp(MouseEventArgs e){pressed=false;base.OnMouseUp(e);Invalidate();}
   protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
   protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
   protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
   protected override void OnPaint(PaintEventArgs e){
     var g=e.Graphics;var bg=Parent==null?Ink:Parent.BackColor;
     g.Clear(bg);
     Color top=IconOnly&&!hovering?bg:Primary&&Enabled?Violet:SoftTop;
     Color bottom=IconOnly&&!hovering?bg:Primary&&Enabled?Color.FromArgb(96,46,175):SoftBase;
     if(Enabled&&hovering){top=Primary?Color.FromArgb(141,77,227):Color.FromArgb(43,31,62);bottom=Primary?Violet:SoftTop;}
     if(Enabled&&pressed){top=Primary?Color.FromArgb(94,47,163):SoftBase;bottom=Primary?Violet:SoftTop;}
     SoftFill(g,ClientRectangle,top,bottom,9);
     if(Glyph!=null)Glyph(g);
     if(!IconOnly){
       Rectangle textRect=new Rectangle(Padding.Left+3,Padding.Top,Math.Max(1,Width-Padding.Horizontal-6),Math.Max(1,Height-Padding.Vertical));
       var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
         (TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter);
       TextRenderer.DrawText(g,Text,Font,textRect,Enabled?ForeColor:Color.FromArgb(132,118,151),flags);
     }
     if(Focused&&ShowFocusCues&&Enabled){
       int x=TextAlign==ContentAlignment.MiddleLeft?12:Width/2-6;
       using(var p=new Pen(Pink,1))g.DrawLine(p,x,Height-5,x+12,Height-5);
     }
   }
 }
 static void ClipRound(Control c,int radius){
   Action clip=()=>{
     if(c.ClientSize.Width<=1||c.ClientSize.Height<=1)return;
     using(var path=Rounded(new RectangleF(0,0,c.Width,c.Height),radius)){
       var previous=c.Region;c.Region=new Region(path);if(previous!=null)previous.Dispose();
     }
   };
   c.SizeChanged+=(s,e)=>clip();clip();
 }
 static SoftButton ButtonAt(Control parent,string text,int x,int y,int w,int h,bool primary=false){
   var b=new SoftButton{Text=text,Primary=primary,FlatStyle=FlatStyle.Flat,BackColor=primary?Violet:Card,ForeColor=TextColor,Font=new Font("Segoe UI Semibold",10),UseVisualStyleBackColor=false};
   b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(139,70,221):Color.FromArgb(45,32,62);
   b.SetBounds(x,y,w,h);parent.Controls.Add(b);return b;
 }
 static void Line(Control p,int x,int y,int w){
   var l=new Panel{BackColor=Edge};l.SetBounds(x,y,w,1);p.Controls.Add(l);
 }
 class PickerList:ListBox{
   public event EventHandler ViewChanged;
   public int VisibleRows{get{return Math.Max(1,ClientSize.Height/Math.Max(1,ItemHeight));}}
   public int LastTop{get{return Math.Max(0,Items.Count-VisibleRows);}}
   public PickerList(){
     BorderStyle=BorderStyle.None;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=22;IntegralHeight=false;
     BackColor=Card;ForeColor=TextColor;Font=Ui;HorizontalScrollbar=false;
   }
   public void SetTop(int index){
     if(Items.Count>0)TopIndex=Math.Max(0,Math.Min(LastTop,index));
     if(ViewChanged!=null)ViewChanged(this,EventArgs.Empty);
   }
   protected override void WndProc(ref Message m){
     base.WndProc(ref m);
     if((m.Msg==0x115||m.Msg==0x20A||m.Msg==0x100||m.Msg==0x101||m.Msg==0x186||m.Msg==0x197||m.Msg==0x5)&&ViewChanged!=null)
       ViewChanged(this,EventArgs.Empty);
   }
   protected override void OnDrawItem(DrawItemEventArgs e){
     if(e.Index<0||e.Index>=Items.Count)return;
     bool selected=(e.State&DrawItemState.Selected)!=0;
     using(var bg=new SolidBrush(selected?Color.FromArgb(74,39,115):Card))e.Graphics.FillRectangle(bg,e.Bounds);
     Rectangle bounds=new Rectangle(e.Bounds.X+9,e.Bounds.Y,Math.Max(1,e.Bounds.Width-22),e.Bounds.Height);
     TextRenderer.DrawText(e.Graphics,Convert.ToString(Items[e.Index]),Font,bounds,selected?Color.White:TextColor,
       TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   }
   public void ThemeViewport(){
     if(Width<1||Height<1)return;
     var visible=Math.Max(1,Width-(LastTop>0?SystemInformation.VerticalScrollBarWidth+2:0));
     using(var path=Rounded(new RectangleF(0,0,visible,Height),7)){
       var previous=Region;Region=new Region(path);if(previous!=null)previous.Dispose();
     }
     if(ViewChanged!=null)ViewChanged(this,EventArgs.Empty);
   }
 }
 class PickerScroll:Control{
   readonly PickerList list;
   int drag=-1;
   public PickerScroll(PickerList source){
     list=source;DoubleBuffered=true;TabStop=false;Cursor=Cursors.Hand;
     BackColor=Ink;AccessibleName="Purple scroll bar";
     list.ViewChanged+=(s,e)=>Invalidate();
   }
   Rectangle Thumb(){
     int h=Math.Max(1,Height-10);
     int thumb=Math.Min(h,Math.Max(18,(int)Math.Round(h*list.VisibleRows/(double)Math.Max(1,list.Items.Count))));
     int travel=h-thumb;
     int y=5+(int)Math.Round(travel*list.TopIndex/(double)Math.Max(1,list.LastTop));
     return new Rectangle(5,y,Math.Max(3,Width-10),thumb);
   }
   protected override void OnPaint(PaintEventArgs e){
     e.Graphics.Clear(BackColor);
     if(list.LastTop<1)return;
     SoftFill(e.Graphics,new Rectangle(5,5,Math.Max(3,Width-10),Math.Max(1,Height-10)),Color.FromArgb(35,23,53),Card,4);
     SoftFill(e.Graphics,Thumb(),Color.FromArgb(178,104,247),Violet,4);
   }
   protected override void OnMouseDown(MouseEventArgs e){
     base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||list.LastTop<1)return;
     var thumb=Thumb();
     if(e.Y>=thumb.Top&&e.Y<thumb.Bottom){drag=e.Y-thumb.Top;Capture=true;}
     else list.SetTop(list.TopIndex+(e.Y<thumb.Top?-list.VisibleRows:list.VisibleRows));
   }
   protected override void OnMouseMove(MouseEventArgs e){
     base.OnMouseMove(e);if(drag<0||!Capture)return;
     int travel=Math.Max(1,Height-10-Thumb().Height);
     list.SetTop((int)Math.Round((e.Y-drag-5)*list.LastTop/(double)travel));
   }
   protected override void OnMouseUp(MouseEventArgs e){
     base.OnMouseUp(e);drag=-1;Capture=false;
   }
   protected override void OnMouseWheel(MouseEventArgs e){
     base.OnMouseWheel(e);if(e.Delta!=0)list.SetTop(list.TopIndex-Math.Sign(e.Delta)*Math.Max(1,SystemInformation.MouseWheelScrollLines));
   }
   #if TEST_HARNESS
   public void ExerciseScroll(){
     if(list.LastTop<1)return;
     int was=list.TopIndex;
     list.SetTop(0);
     OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,8,Height/2,-120));
     if(list.TopIndex<1)throw new Exception("Purple scroll wheel did not move the list.");
     list.SetTop(0);
     var thumb=Thumb();
     OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,8,thumb.Top+2,0));
     OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,8,Height-7,0));
     OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,8,Height-7,0));
     if(list.TopIndex!=list.LastTop)throw new Exception("Purple scroll drag did not reach the last row.");
     list.SetTop(was);
   }
   #endif
 }
 class Picker:SoftButton{
   public readonly List<object> Items=new List<object>();
   public event EventHandler SelectedIndexChanged;
   int chosen=-1;
   public bool RunnerPicker; public string DialogHeading;
   bool selecting;
   public int SelectedIndex{
     get{return chosen;}
     set{
       if(value< -1||value>=Items.Count||value==chosen)return;
       chosen=value;
       string v=SelectedItem as string;
       Text=v==null?"Choose a runner   ▾":(RunnerPicker?Path.GetFileName(v):v)+"   ▾";
       if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
     }
   }
   public object SelectedItem{get{return chosen<0?null:Items[chosen];}set{SelectedIndex=Items.IndexOf(value);}}
   protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
     if(keyData==Keys.Down||keyData==Keys.Up||keyData==(Keys.Alt|Keys.Down)){OnClick(EventArgs.Empty);return true;}
     return base.ProcessCmdKey(ref msg,keyData);
   }
   protected override void OnClick(EventArgs e){base.OnClick(e);Choose(null);}
   void Choose(Action<Form,ListBox> ready){
     if(selecting||Items.Count==0)return;
     selecting=true;
     int picked=-1;
     try{
       int w=RunnerPicker?755:410,h=RunnerPicker?344:358;
       using(var d=new Form{Text=DialogHeading??(RunnerPicker?"Select a runner":"Select the keyboard spawn key"),ClientSize=new Size(w,h),BackColor=Ink,ForeColor=TextColor,
         Font=Ui,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
         AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi})
       using(var list=new PickerList()){
         LabelAt(d,DialogHeading??(RunnerPicker?"Detected GTA VI runners":"Keyboard spawn key"),16,12,w-32,38,21,TextColor,true);
         foreach(var v in Items)list.Items.Add(v);
         list.AccessibleName=d.Text;
                  list.SetBounds(18,60,w-36,h-124);d.Controls.Add(list);
         int railWidth=SystemInformation.VerticalScrollBarWidth+2;
         var scroll=new PickerScroll(list);
         scroll.SetBounds(list.Right-railWidth,list.Top,railWidth,list.Height);
         d.Controls.Add(scroll);scroll.BringToFront();
         d.Shown+=(sender,args)=>{list.ThemeViewport();scroll.Visible=list.LastTop>0;};
         list.SizeChanged+=(sender,args)=>{list.ThemeViewport();scroll.SetBounds(list.Right-railWidth,list.Top,railWidth,list.Height);scroll.Visible=list.LastTop>0;};
         list.SelectedIndex=chosen>=0?chosen:0;
         var cancel=ButtonAt(d,"Cancel",w-241,h-49,100,33);cancel.DialogResult=DialogResult.Cancel;d.CancelButton=cancel;
         var use=ButtonAt(d,"Use selection",w-132,h-49,114,33,true);use.DialogResult=DialogResult.OK;d.AcceptButton=use;
         list.DoubleClick+=(s,eventArgs)=>{if(list.SelectedIndex>=0)d.DialogResult=DialogResult.OK;};
         d.ActiveControl=list;
         if(ready!=null)d.Shown+=(s,eventArgs)=>d.BeginInvoke(new Action(()=>ready(d,list)));
         if(d.ShowDialog(FindForm())==DialogResult.OK)picked=list.SelectedIndex;
       }
     }finally{selecting=false;}
     if(picked>=0)SelectedIndex=picked;
   }
   #if TEST_HARNESS
   public void ExerciseChoice(string value){
     var index=Items.IndexOf(value);
     if(index<0)throw new Exception("No test binding "+value);
     var original=SelectedIndex;
     Choose((form,list)=>{list.SelectedIndex=index;form.CancelButton.PerformClick();});
     if(SelectedIndex!=original)throw new Exception("Cancelling changed a binding.");
     Choose((form,list)=>{form.Controls.OfType<PickerScroll>().Single().ExerciseScroll();list.SelectedIndex=index;form.AcceptButton.PerformClick();});
     if(SelectedIndex!=index)throw new Exception("Applying a picker choice failed.");
   }
   public void Exercise(int cycles){
     if(Items.Count<2)throw new Exception("Exercise needs multiple choices.");
     for(int i=0;i<cycles;i++){
       int selection=i%Items.Count;
       Choose((form,list)=>{list.SelectedIndex=selection;form.AcceptButton.PerformClick();});
       if(SelectedIndex!=selection)throw new Exception("Selected value was not saved.");
       Choose((form,list)=>{list.SelectedIndex=(selection+1)%Items.Count;form.CancelButton.PerformClick();});
       if(SelectedIndex!=selection)throw new Exception("Cancel changed the selected value.");
     }
   }
   #endif
 }
 static Picker ComboAt(Control p,int x,int y,int w){
   var c=new Picker{FlatStyle=FlatStyle.Flat,BackColor=Card,ForeColor=TextColor,Font=Ui,Text="Choose a runner   ▾",
     TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,8,0),UseVisualStyleBackColor=false};
   c.FlatAppearance.BorderSize=0;c.FlatAppearance.MouseOverBackColor=Color.FromArgb(45,32,62);
   c.SetBounds(x,y,w,30);p.Controls.Add(c);return c;
 }
 class Hero : Control {
   Bitmap poster;
   public Hero(){
     DoubleBuffered=true;
     BackColor=Ink;
     using(var image=Assembly.GetExecutingAssembly().GetManifestResourceStream("hero.png")){
       if(image==null)throw new InvalidOperationException("The setup artwork is missing.");
       using(var bitmap=new Bitmap(image))poster=new Bitmap(bitmap);
     }
   }
   protected override void Dispose(bool disposing){if(disposing&&poster!=null){poster.Dispose();poster=null;}base.Dispose(disposing);}
   protected override void OnPaint(PaintEventArgs e){
     base.OnPaint(e);
     if(poster==null)return;
     var content=new Rectangle(8,12,poster.Width-8,poster.Height-20);
     double scale=Math.Min((double)ClientSize.Width/content.Width,(double)ClientSize.Height/content.Height);
     int w=(int)Math.Round(content.Width*scale),h=(int)Math.Round(content.Height*scale);
     int x=(ClientSize.Width-w)/2,y=(ClientSize.Height-h)/2;
     e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
     e.Graphics.DrawImage(poster,new Rectangle(x,y,w,h),content,GraphicsUnit.Pixel);
   }
 }
 class SetupWindow:Form{
   readonly Picker runners,keys;
   readonly Label dest,status,detail,controllerNote;
   Bindings draft=new Bindings();
   readonly SoftButton install,repair,updates,remove;
   public SetupWindow(string selected){
     Text=Title;Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
     ClientSize=new Size(972,575);BackColor=Ink;ForeColor=TextColor;Font=Ui;
     StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
     var hero=new Hero();hero.SetBounds(19,20,300,536);Controls.Add(hero);
     updates=ButtonAt(this,"",15,527,29,28);
     updates.FlatAppearance.BorderSize=0;
     updates.FlatAppearance.MouseOverBackColor=Card;
     updates.FlatAppearance.MouseDownBackColor=Edge;
     updates.BackColor=Ink;
     updates.Cursor=Cursors.Hand;
     updates.IconOnly=true;updates.Glyph=g=>{
       var glyphSmoothing=g.SmoothingMode;
       g.SmoothingMode=SmoothingMode.AntiAlias;
       float scale=g.DpiX/96f,cx=updates.ClientSize.Width/2f,cy=updates.ClientSize.Height/2f;
       using(var p=new Pen(updates.Enabled?Color.FromArgb(226,85,233):Muted,1.25f*scale)){
         p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
         Func<float,float,PointF> pt=(x,y)=>new PointF(cx+x*scale,cy+y*scale);
         if(!updates.Enabled){g.DrawArc(p,cx-5*scale,cy-5*scale,10*scale,10*scale,25,275);g.SmoothingMode=glyphSmoothing;return;}
         g.DrawLine(p,pt(0,-5),pt(0,1));
         g.DrawLines(p,new[]{pt(-2.7f,-1.5f),pt(0,1.2f),pt(2.7f,-1.5f)});
         g.DrawLine(p,pt(-4.5f,4.4f),pt(4.5f,4.4f));
       }
     };
     var updateTip=new ToolTip();
     updateTip.SetToolTip(updates,"Check for updates");
     Disposed+=(sender,args)=>updateTip.Dispose();
     updates.BringToFront();
     updates.AccessibleName="Check for installer updates";
     updates.Click+=(s,e)=>OpenUpdates();
     LabelAt(this,"O P P R E S S O R   M K   I I",346,29,580,21,9,Pink,true);
     LabelAt(this,"Ready for takeoff?",343,59,592,58,32,TextColor,true);
     LabelAt(this,"Choose your runner and set your keyboard spawn key.",347,117,590,28,11,Muted);
     Line(this,347,157,602);
     LabelAt(this,"GTA VI RUNNER",347,177,420,22,9.4f,Pink,true);
     runners=ComboAt(this,347,207,486);runners.RunnerPicker=true;runners.AccessibleName="GTA VI runner";
     ButtonAt(this,"Browse…",846,205,103,31).Click+=(s,e)=>Browse();
     dest=LabelAt(this,"",348,244,602,24,9,Muted);
     LabelAt(this,"KEYBOARD SPAWN",347,286,390,24,9.4f,Pink,true);
     keys=ComboAt(this,347,318,180);keys.AccessibleName="Keyboard spawn key";
     keys.Items.AddRange(Bindings.KeyCodes.Keys.Where(x=>x!="Shift").Cast<object>());
     keys.SelectedItem=draft.KeyName(0);
     keys.SelectedIndexChanged+=(s,e)=>{if(keys.SelectedItem!=null)draft.K[0]=Bindings.KeyCodes[(string)keys.SelectedItem];};
     controllerNote=LabelAt(this,"On foot  /  "+draft.PadName(0),542,321,253,29,9.5f,Muted);
     ButtonAt(this,"All controls...",813,316,136,34).Click+=(s,e)=>{
       var selectedControls=EditBindings(this,draft);
       if(selectedControls!=null){draft=selectedControls;keys.SelectedItem=draft.KeyName(0);controllerNote.Text="On foot  /  "+draft.PadName(0);}
     };
     var info=new SoftCard();info.SetBounds(347,377,602,90);Controls.Add(info);

     status=LabelAt(info,"",15,13,569,27,11,Mint,true);
     detail=LabelAt(info,"",15,42,569,36,9.5f,Muted);
     repair=ButtonAt(info,"Repair VISE...",445,27,140,35);repair.Visible=false;repair.Click+=(s,e)=>RunRepair();
     Line(this,347,489,602);
     remove=ButtonAt(this,"Uninstall"+(char)0x2026,347,510,125,39);remove.Click+=(sender,args)=>Remove();
     var exit=ButtonAt(this,"Close",697,510,103,39);exit.Click+=(s,e)=>Close();CancelButton=exit;
     install=ButtonAt(this,"Install  →",811,510,138,39,true);install.Click+=(s,e)=>RunInstall();AcceptButton=install;
     runners.SelectedIndexChanged+=(s,e)=>RefreshState(true);
     var found=Detect(null);
     foreach(string p in found)runners.Items.Add(p);
     if(selected!=null)SelectRunner(FindRunner(selected));
     else if(runners.Items.Count>0)runners.SelectedIndex=0;else RefreshState(false);
   }
   [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
   static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
   protected override void OnHandleCreated(EventArgs e){
     base.OnHandleCreated(e);
     try{int dark=1;if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(Handle,19,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   }
   #if TEST_HARNESS
   public void ExerciseUpdates(){
     if(!updates.Visible||!updates.Enabled||updates.Left!=15||updates.Top!=527||updates.Width>32||updates.Bottom>ClientSize.Height||updates.Text!="")
       throw new Exception("Updates is not available in the lower-left corner.");
     updates.PerformClick();
   }
   public void ExerciseRepair(){if(!repair.Visible||!repair.Enabled)throw new Exception("Repair button unavailable.");repair.PerformClick();}
   public void ExercisePickers(string runner){
     SelectRunner(FindRunner(runner));
     runners.Exercise(12);keys.Exercise(24);
   }
   #endif
   string Selection{get{return runners.SelectedItem as string;}}
   void SelectRunner(string exe){
     int i=runners.Items.IndexOf(exe);
     if(i<0){i=runners.Items.Count;runners.Items.Add(exe);}
     runners.SelectedIndex=i;
   }
   void Browse(){
     using(var p=new OpenFileDialog{Title="Choose the actual GTA VI runner executable",Filter="Runner executable (*.exe)|*.exe",CheckFileExists=true}){
       if(p.ShowDialog(this)!=DialogResult.OK)return;
       try{SelectRunner(FindRunner(p.FileName));}catch(Exception e){Error(e);}
     }
   }
   void Error(Exception ex){MessageBox.Show(this,ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   void RefreshState(bool updateKey){
     string exe=Selection;
     install.Enabled=remove.Enabled=false;repair.Visible=false;detail.Width=569;AcceptButton=install;
     if(updateKey){draft=new Bindings();keys.SelectedItem=draft.KeyName(0);controllerNote.Text="On foot  /  "+draft.PadName(0);}
     install.Text="Install  →";
     if(exe==null){dest.Text="No runner selected. Browse to your runner’s .exe.";status.Text="Select a runner";detail.Text="Setup keeps all files inside the selected runner folder.";return;}
     string r=Path.GetDirectoryName(exe);
     dest.Text=r;
     try{
       var state=ReadReceipts(exe,Payload());
       bool active=state.Mod.Keys.Any(File.Exists)&&!state.ForeignScript;
       if(active&&updateKey){
         string installed=Under(r,"scripts/native_oppressor.luau");
         if(File.Exists(installed)){
           draft=Bindings.Installed(installed);
           keys.SelectedItem=draft.KeyName(0);
           controllerNote.Text="On foot  /  "+draft.PadName(0);
         }
       }
       if(active)install.Text="Save controls";
       var payload=Payload();bool full=FullVise(r,exe,payload);bool partial=AnyVise(r,payload);
       bool legacy=File.Exists(Under(r,"mods/Oppressor-Native-Preview.dll"))||
         File.Exists(Path.Combine(Path.GetDirectoryName(r)??r,"mods","Oppressor-Native-Preview.dll"));
       status.ForeColor=(!full&&partial)||legacy||state.ForeignScript?Pink:Mint;
       status.Text=legacy?"Older Oppressor bridge found":state.ForeignScript?"Edited Oppressor script found":partial&&!full?"Incomplete VISE installation":active?"Oppressor installed":full?"VISE detected  /  keep existing install":"Ready  /  VISE included";
       detail.Text=legacy?"Use a separate runner folder for this edition.":state.ForeignScript?"Setup won't overwrite or remove a script it can't verify.":partial&&!full?"Restore missing VISE files before installing.":active?"Oppressor is installed. Edit the bindings and click Save controls.":full?"Installs the mod only. Existing VISE files are not replaced.":"Setup adds VISE with ViceHook, Luau and VFS. GTA archives stay untouched.";
       install.Enabled=!legacy&&!state.ForeignScript&&(full||!partial);
       if(!legacy&&partial&&!full){repair.Visible=true;detail.Width=414;AcceptButton=repair;}
       remove.Enabled=!state.ForeignScript&&(active||state.Vise.Keys.Any(File.Exists));
     }catch(Exception e){status.ForeColor=Pink;status.Text="Can't verify this runner";detail.Text=e.Message;}
   }
   async void OpenUpdates(){
     var feed=GithubReleases(OfficialGithubRepo);
     if(feed==null){
       ShowUpdateSheet(this,"Installer updates","Release feed not connected","This build is not linked to the official release feed yet.",Pink);
       return;
     }
     string stage="Check for updates";
     try{
       updates.Enabled=false;updates.Invalidate();
       var current=new Version(SupportVersion);
       Func<string,int,byte[]> read=(asset,max)=>FlightUpdate.Fetch(feed,asset,max);
       var next=await System.Threading.Tasks.Task.Run(()=>FlightUpdate.Check(read,current));
       if(IsDisposed||Disposing)return;
       if(next==null){
         ShowUpdateSheet(this,"Installer updates","You're up to date","No download needed. You already have the latest installer.",Mint);
         return;
       }
       if(!ShowUpdateSheet(this,"New installer available","Ready to download","The current installer stays in place. Downloading won't change your game or runner.",Mint,next.Version.ToString(),"Download",true))return;
       stage="Download update";
       string path=await System.Threading.Tasks.Task.Run(()=>FlightUpdate.Save(read,next,current,AppDomain.CurrentDomain.BaseDirectory));
       if(IsDisposed||Disposing)return;
       if(!ShowUpdateSheet(this,"Update downloaded","File verified and ready","Open the new installer when you're ready. Your mod stays unchanged until you choose Install.",Mint,next.Version.ToString(),"Open update",true))return;
       stage="Open update";
       FlightUpdate.Launch(path,next);Close();
          }catch(Exception e){
       if(!IsDisposed&&!Disposing){
         string log=null;try{log=WriteFailure(stage,Selection,e);}catch{}
                  var web=e as System.Net.WebException;
         var response=web==null?null:web.Response as System.Net.HttpWebResponse;
         bool needsAccess=response!=null&&(response.StatusCode==System.Net.HttpStatusCode.NotFound||response.StatusCode==System.Net.HttpStatusCode.Unauthorized||response.StatusCode==System.Net.HttpStatusCode.Forbidden);
         string message=needsAccess?"The GitHub release is private or unavailable. If this is a private build, sign in on GitHub and download from Releases.":web!=null?"Could not reach the release feed. Try again later.":e.Message;
         if(response!=null)response.Dispose();
         if(String.IsNullOrWhiteSpace(message)||message.Length>170)message="The update could not finish. The current installer was kept.";
         ShowUpdateSheet(this,"Update couldn’t finish",stage+" failed",message,Pink,null,"Close",false,log);
       }
     }
     finally{if(!IsDisposed&&!Disposing){updates.Enabled=true;updates.Invalidate();}}
   }
   void RunRepair(){
     if(Selection==null)return;
     try{
       string msg=RepairVise(Selection,false,this);
       if(msg!=null)ShowNotice(this,"VISE repair complete",msg,"Done");
     }catch(Exception e){ShowFailure(this,"VISE repair",Selection,e);}finally{RefreshState(false);}
   }
   void RunInstall(){
     if(Selection==null)return;
     try{
       string message=Install(Selection,false,draft);
       if(message!=null)MessageBox.Show(this,message,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);
     }catch(Exception e){ShowFailure(this,install.Text=="Save controls"?"Save controls":"Install",Selection,e);}finally{RefreshState(false);}
   }
   void Remove(){
     if(Selection==null)return;
     try{
       string exe=Selection,r=Path.GetDirectoryName(exe);
       var state=ReadReceipts(exe,Payload());string reason=null;
       try{reason=NoSharedUse(r,state);}catch(Exception e){reason=e.Message;}
       using(var d=new Form{Text="Uninstall  /  "+Path.GetFileName(exe),ClientSize=new Size(590,258),BackColor=Ink,ForeColor=TextColor,
           Font=Ui,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
           AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi}){
         LabelAt(d,"Remove from "+Path.GetFileName(exe),19,17,551,37,21,TextColor,true);
         LabelAt(d,r,21,58,551,23,9,Muted);
         var mod=new RadioButton{Text="Oppressor only  •  recommended",ForeColor=TextColor,Checked=true,AutoSize=true,Location=new Point(23,92)};
         var all=new RadioButton{Text="Oppressor + setup-installed VISE / ViceHook",ForeColor=TextColor,Enabled=reason==null,AutoSize=true,Location=new Point(23,126)};
         d.Controls.AddRange(new Control[]{mod,all});
         LabelAt(d,state.Manual?"Only verified Oppressor files will be archived. VISE and other mods stay installed.":reason??"Only files this setup installed are eligible for removal.",23,161,547,41,9.5f,Muted);
         var cancel=ButtonAt(d,"Cancel",337,209,100,33);cancel.DialogResult=DialogResult.Cancel;d.CancelButton=cancel;
         var confirm=ButtonAt(d,"Continue…",446,209,122,33,true);confirm.DialogResult=DialogResult.OK;d.AcceptButton=confirm;
         if(d.ShowDialog(this)!=DialogResult.OK)return;
         var result=Uninstall(exe,all.Checked,false);
         if(result!=null)ShowNotice(this,"Uninstall complete",result,"Done");
       }
     }catch(Exception e){ShowFailure(this,"Uninstall",Selection,e);}finally{RefreshState(true);}
   }
 }
 [STAThread] static int Main(string[] args){
   string command=args.Length>0?args[0]:"",report=null;
   try{
     #if TEST_HARNESS
     if(command=="--detect"&&args.Length==3){report=args[2];File.WriteAllLines(report,Detect(args[1]));return 0;}
     if(command=="--test-repair"&&args.Length==3){
       report=args[2];File.WriteAllText(report,RepairVise(args[1],true,null));return 0;
     }
     if(command=="--test-controls"&&args.Length==4){
       report=args[2];File.WriteAllText(report,Install(args[1],true,Bindings.Parse(args[3])));return 0;
     }
     if(command=="--test"&&(args.Length==3||args.Length==4)){
       report=args[2];var profile=new Bindings();if(args.Length==4)profile.K[0]=Bindings.KeyCodes[args[3]];File.WriteAllText(report,Install(args[1],true,profile));return 0;
     }
     if(command=="--test-uninstall"&&args.Length==4){
       report=args[2];if(args[3]!="vise"&&args[3]!="mod")throw new Exception("Unknown uninstall scope.");
       File.WriteAllText(report,Uninstall(args[1],args[3]=="vise",true));return 0;
     }
     #endif
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     #if TEST_HARNESS
     if(command=="--exercise-pickers"&&args.Length==4){
       report=args[3];
       Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
       using(var f=new SetupWindow(args[1])){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);
         f.Show();Application.DoEvents();f.ExercisePickers(args[2]);f.Close();Application.DoEvents();
       }
       File.WriteAllText(report,"PASS: both live WinForms pickers selected and cancelled across 72 dialog interactions without error.");
       return 0;
     }
     if(command=="--exercise-repair-dialog"&&(args.Length==3||args.Length==4)){
       report=args[2];string screenshot=Path.ChangeExtension(report,"png");int hits=0;bool expectFailure=args.Length==4;
       Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
       using(var f=new SetupWindow(args[1]))using(var t=new Timer{Interval=80}){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.Show();Application.DoEvents();
         t.Tick+=(s,e)=>{
           var dialog=Application.OpenForms.OfType<PurpleNotice>().LastOrDefault();
           if(dialog==null)return;
           hits++;
           if(hits==1&&!expectFailure){dialog.DialogResult=DialogResult.OK;return;}
           t.Stop();
           try{
             using(var b=new Bitmap(dialog.Width,dialog.Height)){
               dialog.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
               b.Save(screenshot,System.Drawing.Imaging.ImageFormat.Png);
             }
           }finally{dialog.DialogResult=DialogResult.OK;}
         };
         t.Start();f.ExerciseRepair();t.Stop();f.Close();
       }
       if(hits!=(expectFailure?1:2))throw new Exception("Unexpected repair dialog flow.");
       File.WriteAllText(report,"PASS: both actual modal dialogs opened.");return 0;
     }
     if(command=="--exercise-updates"&&args.Length==3){
       report=args[2];bool opened=false;
       var valid=GithubReleases("https://github.com/example/flight-edition");
       if(valid==null||valid.AbsoluteUri!="https://github.com/example/flight-edition/releases"||
          GithubReleases("https://github.com/example/flight-edition/releases/").AbsoluteUri!=valid.AbsoluteUri||
          GithubReleases("https://github.com.evil.example/a/b")!=null||
          GithubReleases("https://user@github.com/a/b")!=null||
          GithubReleases("http://github.com/a/b")!=null||GithubReleases("https://github.com/a/b?x=1")!=null)
         throw new Exception("GitHub Releases target validation failed.");
       using(var f=new SetupWindow(args[1]))using(var t=new Timer{Interval=90}){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.Show();Application.DoEvents();
         t.Tick+=(s,e)=>{
           var d=Application.OpenForms.OfType<UpdateSheet>().LastOrDefault();
           if(d==null)return;
                      opened=d.Controls.OfType<Label>().Any(b=>b.Text=="Release feed not connected")&&
             d.Controls.OfType<SoftCard>().Any(card=>card.Controls.OfType<Label>().Any(b=>b.Text==DisplayVersion))&&
             !d.Controls.OfType<TextBox>().Any();
           using(var shot=new Bitmap(d.Width,d.Height)){
             d.DrawToBitmap(shot,new Rectangle(0,0,shot.Width,shot.Height));
             shot.Save(Path.Combine(Path.GetDirectoryName(report),"Update-Sheet-Preview.png"),System.Drawing.Imaging.ImageFormat.Png);
           }
           t.Stop();d.DialogResult=DialogResult.OK;
         };
         t.Start();f.ExerciseUpdates();t.Stop();
         using(var b=new Bitmap(f.Width,f.Height)){
           f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));
           b.Save(Path.ChangeExtension(report,"png"),System.Drawing.Imaging.ImageFormat.Png);
         }
         f.Close();
       }
       if(!opened)throw new Exception("The Updates button did not show the unpublished state.");
       File.WriteAllText(report,"PASS: actual Updates button, unpublished notice and GitHub Releases URL validation.");return 0;
     }
     if(command=="--exercise-existing"&&args.Length==3){
       report=args[2];
       using(var f=new SetupWindow(args[1])){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.Show();Application.DoEvents();
         var button=f.Controls.OfType<Button>().Single(x=>x.Text.StartsWith("Uninstall"));
         var controls=f.Controls.OfType<Button>().Single(x=>x.Text=="Save controls");
         if(!button.Enabled||!controls.Enabled)throw new Exception("Verified manual Oppressor not manageable.");
         f.Close();
       }
       File.WriteAllText(report,"PASS: recognized copy offers Save controls and Uninstall.");return 0;
     }
     if(command=="--exercise-flat-controls"&&args.Length==3){
       report=args[2];bool verified=false;
       using(var f=new SetupWindow(args[1]))using(var t=new Timer{Interval=100}){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.Show();Application.DoEvents();
         if(!f.Controls.OfType<SoftButton>().Any(b=>b.Text.StartsWith("Uninstall")&&!b.Enabled))throw new Exception("Uninstall theme or disabled state not preserved.");
         if(f.Controls.OfType<Button>().Any(b=>b.FlatAppearance.BorderSize!=0))throw new Exception("Unexpected main button border.");
         t.Tick+=(sender,events)=>{
           var d=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text=="Oppressor Controls");
           if(d==null)return;
           t.Stop();
           try{
             var boxes=d.Controls.OfType<Picker>().ToArray();
             if(d.Controls.OfType<ComboBox>().Any()||boxes.Length!=ControlNames.Length*2||boxes.Any(x=>x.FlatAppearance.BorderSize!=0||x.BackColor!=Card))
               throw new Exception("Controls dropdown theme mismatch.");
             if(d.Controls.OfType<Button>().Any(b=>b.FlatAppearance.BorderSize!=0))throw new Exception("Unexpected modal button border.");
             boxes.Single(x=>x.AccessibleName==ControlNames[0]+" keyboard").ExerciseChoice("F8");
             boxes.Single(x=>x.AccessibleName==ControlNames[0]+" controller").ExerciseChoice("B / Circle");
             using(var bitmap=new Bitmap(d.Width,d.Height)){
               d.DrawToBitmap(bitmap,new Rectangle(0,0,d.Width,d.Height));
               bitmap.Save(Path.ChangeExtension(report,"png"),System.Drawing.Imaging.ImageFormat.Png);
             }
             verified=true;
             d.AcceptButton.PerformClick();
           }finally{if(d.DialogResult==DialogResult.None)d.DialogResult=DialogResult.Cancel;}
         };
         t.Start();
                  f.Controls.OfType<Button>().Single(x=>x.Text=="All controls...").PerformClick();t.Stop();
         if(!f.Controls.OfType<Picker>().Any(x=>!x.RunnerPicker&&Equals(x.SelectedItem,"F8"))||
            !f.Controls.OfType<Label>().Any(x=>x.Text.Contains("B / Circle")))throw new Exception("Picked bindings did not persist into Setup.");
         f.Close();
       }
       if(!verified)throw new Exception("Control dialog did not verify.");
       File.WriteAllText(report,"PASS: all 14 selectors use themed pickers; keyboard and controller changes apply; Cancel preserves choices.");return 0;
     }
     if(command=="--preview"&&args.Length==3){
       using(var f=new SetupWindow(args[1]))using(var b=new Bitmap(f.Width,f.Height)){
         f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-16000,-16000);f.Show();Application.DoEvents();f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));b.Save(args[2],System.Drawing.Imaging.ImageFormat.Png);
       }
       return 0;
     }
     #endif
     Application.Run(new SetupWindow(args.Length==1?args[0]:null));return 0;
   }catch(Exception e){
     if(report!=null)File.WriteAllText(report,e.Message);
     else ShowFailure(null,"Setup",null,e);
     return 1;
   }
 }
}

