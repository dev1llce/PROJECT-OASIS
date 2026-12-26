using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Workshop {
    // A release is a single compatible set. The feed cannot supply archive paths,
    // download hosts, scripts, game versions or a different default for new garages.
    internal sealed class ViseRelease {
        internal const string Target="1.0.2.1";
        internal readonly string Version, ZipHash, ZipName, Root;
        internal readonly bool Modern;
        readonly Dictionary<string,string> pins;
        internal ViseRelease(string version,bool modern,string hash,Dictionary<string,string> components) {
            Version=version;Modern=modern;ZipHash=hash;
            var stem="VISE-Runner-Bundle-"+version+"-windows-x64";
            ZipName=stem+".zip";Root=stem+"/";
            pins=new Dictionary<string,string>(components,StringComparer.OrdinalIgnoreCase);
        }
        internal string Hash(string relative) {return pins[relative.Replace('\\','/')];}
        internal bool Matches(string root,string relative) {
            return MatchesPath(Path.Combine(root,relative),relative);
        }
        internal bool MatchesPath(string path,string relative) {
            return Profile.ViseDigest(path)==Hash(relative);
        }
        internal bool SameAs(ViseRelease other) {
            return other!=null && Version==other.Version && ZipHash==other.ZipHash && Modern==other.Modern &&
                pins.All(f=>other.Hash(f.Key)==f.Value);
        }
        internal bool Complete(Dictionary<string,string> files) {
            return files.Count==pins.Count && pins.Keys.All(files.ContainsKey);
        }
    }

    internal static partial class Profile {
        internal static string ViseDigest(string path) {
            try {
                if(!IsFile(path))return "";
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var sha=SHA256.Create()){
                    if(!Vice.SingleFile(file)||file.Length==0||file.Length>32*1024*1024)return "";
                    return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
                }
            }catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}
        }
    }

    internal static class ViseCatalog {
        internal static readonly ViseRelease Legacy=new ViseRelease("0.9.0",false,
            "267DC614118ADE7307A99246EAEE01C975920D6EBA5134F08EB2EFDDFF7BCE6D",new Dictionary<string,string>{
                {"vise_core.dll","04D12E4D1D73B2AC91419835F56573BC11949B76BFFAB71738745C8AB8AACC3C"},
                {"xinput1_4.dll","5D413B7A489C162140555534951ED3C1959BF840BB6C35DE3AE3737ADD4AB6FC"},
                {"plugins/vise-vfs.asi","F2D7E5485376B89066727081E691B1AAD7849F755DA88A6BC7C6F0902AF715EB"},
                {"plugins/vise-textures.asi","AD3E7FB2C02D42BAD7E6E276DE21D1FD478D0C2A768B12511003EB8FCFFF02BA"},
                {"plugins/vise-menu.asi","C4C90B64FF4AE8EC20396C7476678CD647B181FE3F8145CAAA5B0518EB4FFA78"},
                {"profiles/1.0.2.1.json","4716AFF968E8541F5920D983673C901961A6A1DB96353110E928FF70D6BDFA22"},
                {"profiles/natives.1.0.2.1.json","2AE5631F14F1C71BA3309EC6371226841128AF288C10C6068C3819B2E24E15FD"},
                {"vise-bundle.json","308A3731EB86AB5AF1161ED0F248D2DFA94396FB2A0FC7B8A7D1F80F42AA199F"}
            });
        internal static readonly ViseRelease Latest=new ViseRelease("1.0.1",true,
            "A9AE6EE1613E7694533BCDE234D1968EA126F23F9D5BCB9406055F05698D5CFF",new Dictionary<string,string>{
                {"vise_core.dll","A46853CCD54BC81CE37C2FAC0BB235AD809AA6D951B38BE413B601768FA4E23F"},
                {"xinput1_4.dll","6DB6F97E6F0D39097F67EADC37CC87D8290CFCBAFCD62690AA6E5F056CC1FDF6"},
                {"plugins/vise-vfs.asi","C940B0179A0386A45DF18A93574CCDA7B9374CAAF86B170607177B0B3D333426"},
                {"plugins/vise-textures.asi","A4E78B2748675409E13EB57DB6AE6F9F7FA7EDB0DB0444AB5CFE8E6687CE71A1"},
                {"plugins/vise-menu.asi","62335E7EE1A3DA2902F99F5265C53F109CA86FB68C485002A0FBC45F59168F13"},
                {"profiles/1.0.2.1.json","4F13109F83F8010214A173D26952297BA84E72FDE2EA01D2E1ECB859873F2BE4"},
                {"profiles/natives.1.0.2.1.json","2AE5631F14F1C71BA3309EC6371226841128AF288C10C6068C3819B2E24E15FD"},
                {"vise-bundle.json","3815A768562888968166CAE30DD3FFCD639D5F126EB5952A14D0316ACF0690D6"}
            });
        // Cache refresh only stages the next launch. A transaction, scan or
        // rollback cannot switch to a different set of pins halfway through.
        static volatile ViseRelease[] active={Legacy,Latest};
        internal static string[] Versions {get{return active.Select(x=>x.Version).ToArray();}}
        internal static ViseRelease Get(string version) {
            return Array.Find(active,r=>r.Version==version);
        }
        // Existing 0.9.0 stream-only layouts may include a custom host.
        // Retain that workflow, but never accept another listed kit's files.
        internal static bool StreamComponent(ViseRelease r,string path,string name) {
            var hash=Profile.ViseDigest(path);
            return hash==r.Hash(name)||(!r.Modern&&!active.Any(x=>x.Hash(name)==hash));
        }
        internal static ViseRelease Detect(string root) {
            if(String.IsNullOrEmpty(root))return null;
            try {
                var path=Path.Combine(root,"vise-bundle.json");
                GarageFile.Safe(path);
                if(File.Exists(path)){
                    var fields=GarageFile.Json.Deserialize<Dictionary<string,object>>(GarageFile.Read(path,128*1024));
                    return FromManifest(fields);
                }
                if(Directory.Exists(path))return null;
                string hash=Profile.ViseDigest(Path.Combine(root,"vise_core.dll"));
                return Array.Find(active,r=>r.Hash("vise_core.dll")==hash);
            }catch(Exception){return null;}
        }
        internal static ViseRelease FromManifest(Dictionary<string,object> fields) {
            var r=Get(GarageFile.Get(fields,"version"));
            if(r==null||GarageFile.Get(fields,"target_build")!=ViseRelease.Target)return null;
            // Some pre-existing 0.9.0 hosts have a minimal manifest without platform.
            if((r.Modern||fields.ContainsKey("platform"))&&GarageFile.Get(fields,"platform")!="windows-x64")return null;
            return r;
        }
        internal static void Initialize(string home) {
            var feed=new ViseFeed(home);
            active=feed.Read().Releases;
#if !TEST_BUILD
            System.Threading.Tasks.Task.Run(()=>feed.Refresh());
#endif
        }
        internal sealed class Snapshot {
            internal readonly int Sequence;
            internal readonly ViseRelease[] Releases;
            internal Snapshot(int seq,ViseRelease[] releases){Sequence=seq;Releases=releases;}
            internal bool Extends(Snapshot previous) {
                return Sequence>previous.Sequence && previous.Releases.All(a=>Releases.Any(b=>a.SameAs(b)));
            }
        }
        internal static Snapshot BuiltIn {get{return new Snapshot(0,new[]{Legacy,Latest});}}
        static void Check(bool good){if(!good)throw new InvalidDataException("Invalid VISE compatibility catalog.");}
        static bool Digest(string s){return Regex.IsMatch(s,@"\A[A-F0-9]{64}\z");}
        // Only allow additional reviewed versions of the same Windows runner
        // contract. New capability types and layouts require a client update.
        internal static Snapshot Parse(byte[] signedBody) {
            var json=new JavaScriptSerializer{MaxJsonLength=ViseFeed.Limit,RecursionLimit=8};
            var f=json.Deserialize<Dictionary<string,object>>(new UTF8Encoding(false,true).GetString(signedBody));
            Check(f!=null&&f.Count==5&&GarageFile.Get(f,"format")=="project-oasis/vise-compatibility/1"&&
                GarageFile.Get(f,"target_build")==ViseRelease.Target&&GarageFile.Get(f,"platform")=="windows-x64"&&
                f["sequence"] is int && (int)f["sequence"]>0);
            var map=f["releases"] as Dictionary<string,object>;
            Check(map!=null&&map.Count<=64);
            var all=new List<ViseRelease>{Legacy,Latest};
            foreach(var item in map){
                var row=item.Value as Dictionary<string,object>;
                Version ver;
                Check(Regex.IsMatch(item.Key,@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"));
                Check(Version.TryParse(item.Key,out ver)&&ver.ToString(3)==item.Key&&ver.Major<=65534&&ver.Minor<=65534&&ver.Build<=65534);
                Check(row!=null&&row.Count==3&&Digest(GarageFile.Get(row,"sha256")));
                var adapter=GarageFile.Get(row,"adapter");
                Check(adapter=="runner-1" || (adapter=="runner-090" && item.Key==Legacy.Version));
                var files=row["files"] as Dictionary<string,object>;
                Check(files!=null&&files.All(p=>p.Value is string&&Digest((string)p.Value)));
                var pins=files.ToDictionary(p=>p.Key,p=>(string)p.Value,StringComparer.Ordinal);
                Check(Legacy.Complete(pins));
                var entry=new ViseRelease(item.Key,adapter=="runner-1",GarageFile.Get(row,"sha256"),pins);
                var existing=all.Find(r=>r.Version==entry.Version);
                if(existing!=null)Check(existing.SameAs(entry));
                else {
                    Check(ver>new Version(Latest.Version));
                    Check(!all.Any(r=>r.ZipHash==entry.ZipHash||r.Hash("vise_core.dll")==entry.Hash("vise_core.dll")));
                    all.Add(entry);
                }
            }
            return new Snapshot((int)f["sequence"],all.OrderBy(r=>new Version(r.Version)).ToArray());
        }
    }
}
