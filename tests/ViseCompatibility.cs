using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.IO.Compression;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Workshop {
    internal static class ViseTestKey {
        internal static readonly RSACryptoServiceProvider Key=new RSACryptoServiceProvider(3072,
            new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey});
        internal static readonly string Public=Convert.ToBase64String(Key.ExportCspBlob(false));
    }
    internal static partial class Profile {
        static void PassVise(bool ok,string note){
            if(!ok)throw new Exception(note);
            Console.WriteLine("PASS "+note);
        }
        static byte[] Envelope(object payload){
            var body=Utf8.GetBytes(Json.Serialize(payload));
            return Utf8.GetBytes(Json.Serialize(new {payload=Convert.ToBase64String(body),
                signature=Convert.ToBase64String(ViseTestKey.Key.SignData(body,"SHA256"))}));
        }
        static Map Example(int sequence){
            var files=HostParts.Files.ToDictionary(f=>f.Replace('\\','/'),ViseCatalog.Latest.Hash);
            files["vise_core.dll"]=new string('2',64);
            return new Map{{"format","project-oasis/vise-compatibility/1"},{"sequence",sequence},
                {"target_build","1.0.2.1"},{"platform","windows-x64"},
                {"releases",new Map{{"1.0.2",new Map{{"adapter","runner-1"},{"sha256",new string('3',64)},{"files",files}}}}}};
        }
        static void FeedChecks(string home){
            string folder=Join(home,"Updates"),stamp=Join(folder,"vise-checked.txt"),cache=Join(folder,"vise-compatibility.json");
            var data=Envelope(Example(2));
            int calls=0;
            var feed=new ViseFeed(home,()=>{calls++;return data;});
            PassVise(feed.Read().Releases.Length==2&&!Directory.Exists(folder),"offline built-ins do not touch disk");
            PassVise(feed.Refresh()&&!feed.Refresh()&&calls==1,"verified refresh and 24-hour throttle");
            var current=feed.Read();
            PassVise(current.Sequence==2&&current.Releases.Length==3&&current.Releases[2].Version=="1.0.2"&&
                ViseCatalog.Get("1.0.2")==null,"new release staged without changing an active session");
            var saved=GarageFile.HashFile(cache);
            Action<string,byte[]> reject=(name,bytes)=>{
                data=bytes;File.SetLastWriteTimeUtc(stamp,DateTime.UtcNow.AddDays(-2));
                PassVise(!feed.Refresh()&&GarageFile.HashFile(cache)==saved&&feed.Read().Sequence==2,name);
            };
            var broken=File.ReadAllBytes(cache);
            var index=Utf8.GetString(broken).IndexOf("payload\":\"",StringComparison.Ordinal)+10;
            broken[index]=(byte)(broken[index]==65?66:65);
            reject("bad signature",broken);
            reject("truncated response",new byte[]{123});
            reject("oversized response",new byte[ViseFeed.Limit+1]);
            reject("older sequence",Envelope(Example(1)));
            reject("same sequence",Envelope(Example(2)));
            var f=Example(3);f["format"]="project-oasis/stable/windows-x64/1";reject("wrong signed purpose",Envelope(f));
            f=Example(3);f["target_build"]="1.0.2.2";reject("wrong game",Envelope(f));
            f=Example(3);f["releases"]=new Map();reject("no silent removal",Envelope(f));
            f=Example(3);Child(Child(f,"releases"),"1.0.2")["sha256"]=new string('4',64);
            reject("changed cached pin",Envelope(f));
            f=Example(3);var rows=Child(f,"releases");rows["0.9.0"]=rows["1.0.2"];
            reject("built-in override",Envelope(f));
            f=Example(3);Child(Child(f,"releases"),"1.0.2")["url"]="https://example.invalid";
            reject("external URL",Envelope(f));
            f=Example(3);var pins=(Dictionary<string,string>)Child(Child(f,"releases"),"1.0.2")["files"];
            pins.Remove("vise_core.dll");pins["../outside.dll"]=new string('F',64);
            reject("unexpected component path",Envelope(f));
            File.SetLastWriteTimeUtc(stamp,DateTime.UtcNow.AddDays(-2));
            PassVise(!new ViseFeed(home,()=>{throw new IOException();}).Refresh()&&feed.Read().Sequence==2,"network failure leaves verified cache");
            File.WriteAllBytes(cache,broken);
            PassVise(feed.Read().Releases.Length==2&&feed.Read().Sequence==0,"damaged cache falls back to built-ins");
        }
        static void KitChecks(string kit,ViseRelease r,string home){
            if(String.IsNullOrEmpty(kit))return;
            var info=r.Version+" ";
            var folder=Join(home,"Downloads");
            Directory.CreateDirectory(folder);
            var cached=Join(folder,r.Version+"-"+r.ZipName);
            File.Copy(kit,cached);
            PassVise(Setup.Valid(cached,r.ZipHash),info+"official ZIP hash");
            var stage=Join(Join(home,"drives"),Guid.NewGuid().ToString("N")+".tmp");
            var root=Join(stage,"bin");
            Directory.CreateDirectory(root);
            PassVise(ManagedVise(root)==ViseCatalog.Latest,info+"empty new host defaults to 1.0.1");
            File.Copy(typeof(Profile).Assembly.Location,Join(root,"FixtureRuntime.exe"));
            using(HostComponentStage(home,stage,root,r))HostComponents(root,false,false);
            var g=new GarageStream(root,true);
            PassVise(g.Ready&&g.HasTextures&&!g.PluginWatch&&g.BundleVersion==r.Version&&
                HostParts.Complete(root,r)&&ManagedVise(root)==r&&HostParts.MenuRuntime(root,r),info+"provisioned and verified");
            PassVise(!Has(root,"ViceHook.dll")&&!Has(root,"Install-VISE.cmd"),info+"no bundled bridge or installer");
            PassVise(new GarageStream(root,false).Ready,info+"isolated stream");
            var ini=Join(root,"vise.ini");
            var car=Join(root,@"mods\stream\existing.zft");
            var ledger=Join(root,"vehicle-receipt.json");
            File.WriteAllText(car,"original car");
            File.WriteAllText(ledger,"original receipt");
            var checks=Directory.GetFiles(root,"*",SearchOption.AllDirectories)
                .ToDictionary(n=>n,n=>GarageFile.HashFile(n)+"|"+File.GetLastWriteTimeUtc(n).Ticks);
            for(int i=0;i<3;i++)Require(new GarageStream(root,true).Ready&&ManagedVise(root)==r,"repeat scan");
            PassVise(checks.Count==Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length&&
                checks.All(e=>e.Value==GarageFile.HashFile(e.Key)+"|"+File.GetLastWriteTimeUtc(e.Key).Ticks),
                info+"no changes to existing files, timestamps or receipts on rescan");
            File.WriteAllText(ini,File.ReadAllText(ini).Replace("enable_plugin_watch=false","enable_plugin_watch=true"));
            PassVise(new GarageStream(root,true).PluginWatch,info+"plugin watch detected");
            File.Delete(Join(root,"vise-bundle.json"));
            g=new GarageStream(root,true);
            PassVise(g.Ready&&g.Release==r&&g.BundleVersion==""&&
                !new GarageStream(root,false).Ready,info+"manifestless direct only, stable legacy layout");
            var d=ScanVise("",root);
            var layout=GarageFile.Hash(Utf8.GetBytes(Json.Serialize(new[]{g.Root,g.PluginRoot,g.ModsRoot,"",g.AddonIssue})));
            File.WriteAllText(Settings(home),Json.Serialize(new {game="",runner=root,mode="vise",layout}));
            PassVise(d.viseVersion==r.Version&&CurrentPaths(home,d),info+"pre-update manifestless selection remains valid");
            File.WriteAllText(Settings(home),Json.Serialize(new {game="",runner=root,mode="vise",layout,viseVersion="other"}));
            PassVise(!CurrentPaths(home,d),info+"new selections detect engine changes");
            var tex=Join(root,@"plugins\vise-textures.asi");
            File.AppendAllText(tex,"mismatch");
            bool blocked=false;
            try{ManagedVise(root);}catch(InvalidOperationException){blocked=true;}
            PassVise(blocked&&!r.Matches(root,"plugins/vise-textures.asi")&&File.ReadAllText(car)=="original car",
                info+"mixed components blocked, vehicle preserved");
            File.WriteAllText(Join(root,"vise-bundle.json"),"{\"version\":\"9.9.9\",\"target_build\":\"1.0.2.1\"}");
            PassVise(!new GarageStream(root,true).Ready&&ViseCatalog.Detect(root)==null,info+"unknown manifest is authoritative");
        }
        public static int Main(string[] args){
            try{
                var root=Path.GetDirectoryName(typeof(Profile).Assembly.Location);
                if(args.Length==1){
                    // Production public key. Validate the checked-in feed and
                    // its compiled fallback records without fetching a URL.
                    var body=OasisUpdates.SignedBody(File.ReadAllBytes(args[0]),ViseFeed.Limit);
                    var pins=Child(Json.Deserialize<Map>(Utf8.GetString(body)),"releases");
                    var signed=ViseCatalog.Parse(body);
                    PassVise(pins.ContainsKey("0.9.0")&&pins.ContainsKey("1.0.1")&&signed.Sequence>0&&
                        signed.Releases.Length==pins.Count,"local catalog verifies with the shipping key and built-ins");
                    return 0;
                }
                FeedChecks(Join(root,"feed"));
                KitChecks(Environment.GetEnvironmentVariable("OASIS_TEST_VISE_090"),ViseCatalog.Legacy,Join(root,"old"));
                KitChecks(Environment.GetEnvironmentVariable("OASIS_TEST_VISE_101"),ViseCatalog.Latest,Join(root,"new"));
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{if(args.Length==0)ViseTestKey.Key.Dispose();}
        }
    }
}
