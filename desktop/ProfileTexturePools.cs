using System;
using System.IO;
using System.Security.Cryptography;

namespace Workshop {
    internal static partial class Profile {
        // VODKA's dataDir is a save slot, not the texture root. Only the
        // confirmed runner can receive a local copy of a verified pool.
        static partial class TexturePools {
            // Two known 1.0.2.1 bases. The extended index retains the stock
            // entries and adds 14 historical material keys. Never derive the
            // expected size or digest from a car bundle.
            internal const string Vehicles=@"data\ttdb\vehicles\ttdb_vehicles.ttpf";
            sealed class Pool {
                internal readonly long Bytes;
                internal readonly string Digest;
                internal Pool(long bytes,string digest) { Bytes=bytes; Digest=digest; }
            }
            static readonly Pool Stock=new Pool(195418624,"02ADD8DC1C4F8F485EF8ABC5B4480B746E24FA4A546EB488EC37FF1B4D3C4E34");
            static readonly Pool Extended=new Pool(206642944,"15CB86CC5A5A25FEF21AD3C65B04B7688205758E5AFAF813C099AEF040544FE0");
            const string Occupied="当前配置中的车辆贴图库与所选游戏不匹配。已保留现有文件，请检查配置。";
            const string SourceError="游戏目录中的车辆贴图库缺失或校验失败。请检查所选游戏目录下的 ttdb_vehicles.ttpf。";
            const string Unsafe="车辆贴图目录含有链接或同名文件，未写入。请检查试车配置。";
            const string Missing="当前优先读取的目录缺少车辆贴图库。请检查文件路径。";
            const string Mismatch="车辆贴图库校验失败。仅支持已验证的原版和扩展版文件。";
            const string Space="车辆贴图库空间不足。请为原版预留 187 MiB，扩展版预留 198 MiB。";
            static bool Exists(string root) {
                Require(Local(root)!="",Unsafe);
                string path=root;
                foreach(string part in Vehicles.Split('\\')) {
                    path=Join(path,part);
                    FileAttributes attrs;
                    try { attrs=File.GetAttributes(path); }
                    catch(FileNotFoundException){return false;}
                    catch(DirectoryNotFoundException){return false;}
                    Require((attrs&FileAttributes.ReparsePoint)==0 &&
                        ((attrs&FileAttributes.Directory)!=0)==(part!=Path.GetFileName(Vehicles)),Unsafe);
                }
                return true;
            }
            static Pool Verify(string path,bool gameAsset=false) {
                string reason=Mismatch+"\n"+path;
                Require(IsFile(path),reason);
                using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan)){
                    Require(gameAsset?Vice.ReadOnlyGameAsset(input):Vice.SingleFile(input),Unsafe);
                    var pool=input.Length==Stock.Bytes?Stock:input.Length==Extended.Bytes?Extended:null;
                    Require(pool!=null,reason);
                    using(var sha=new SHA256Cng())
                        Require(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==pool.Digest,reason);
                    return pool;
                }
            }
            static string LegacyRoot(string root) {
                // VISE v0.9.0 runtime.cpp find_game_root: the executable
                // directory wins over its sibling game, even when incomplete.
                foreach(var origin in new[]{root,Join(Path.GetDirectoryName(root),"game")}){
                    string path=Join(origin,@"data\ttdb");
                    GarageFile.Safe(path);
                    if(Directory.Exists(path))return origin;
                }
                return "";
            }
            static bool Modern(Report d) {
                var release=ViseCatalog.Detect(d.pair.runner);
                Require(release!=null,ReviewVise);
                return release.Modern;
            }
            static Pool Inspect(Report d,out bool ready,out bool modern) {
                ready=true;
                Require(d!=null && d.ready && !d.locked,Unsafe);
                string root=d.pair.runner,source=Join(d.pair.game,Vehicles);
                if(!d.directVise)Require(d.isolated && !Same.Equals(root,d.pair.game),Unsafe);
                modern=Modern(d);
                if(modern||d.directVise){
                    string origin=modern?ModernRoot(d):LegacyRoot(root);
                    if(origin!=""){
                        string file=Join(origin,Vehicles);
                        Require(Exists(origin),Missing+"\n"+file);
                        var effective=Verify(file,Same.Equals(origin,d.pair.game)||!Same.Equals(origin,root));
                        if(!d.directVise && !Same.Equals(origin,d.pair.game)){
                            Require(Exists(d.pair.game),Missing+"\n"+source);
                            Require(Verify(source,true)==effective,Occupied+"\n"+file);
                        }
                        return effective;
                    }
                    // Never fill in a partial tree or repair an external game.
                    Require(d.compatible&&!Same.Equals(root,d.pair.game)&&!Has(root,Master),SourceError);
                }
                Require(Exists(d.pair.game),Missing+"\n"+source);
                var pool=Verify(source,true);
                if(!modern && !d.directVise && Exists(root)) {
                    Require(Verify(Join(root,Vehicles))==pool,Occupied);
                    return pool;
                }
                Require(new DriveInfo(Path.GetPathRoot(d.pair.runner)).AvailableFreeSpace>pool.Bytes,Space);
                ready=false;
                return pool;
            }
            internal static void Preflight(Report d) { bool ready,modern; Inspect(d,out ready,out modern); }
            static void CheckTarget(string home,Report d) {
                Require(!TrialBusy(),Vice.Close);
                var current=Confirmed(home);
                if(d.directVise){
                    Require(current!=null&&d.pair.Equal(current.pair)&&d.directLayout==current.directLayout&&
                        current.ready&&CurrentPaths(home,current)&&Same.Equals(d.pair.runner,Runner(home)),Unsafe);
                    return;
                }
                Vice.Target(home,current);
                Require(d.pair.Equal(current.pair) && CurrentPaths(home,d) &&
                    SlotPath(d.pair.runner,d.data,"data") && SlotPath(d.pair.runner,d.cache,"cache"),Unsafe);
            }
            internal static void Prepare(string home,Report d) {
                CheckTarget(home,d);
                bool ready,modern;
                var pool=Inspect(d,out ready,out modern);
                if(ready)return;
                string root=d.pair.runner,source=Join(d.pair.game,Vehicles),dest=Join(root,Vehicles);
                // Stage outside the lookup tree so an interrupted copy can't shadow a good game root.
                string stage=Join(root,".vehicle-pool-"+Guid.NewGuid().ToString("N")+".tmp");
                bool created=false;
                try {
                    using(var src=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
                    using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        Require(src.Length==pool.Bytes && Vice.ReadOnlyGameAsset(src),SourceError);
                        src.CopyTo(output,131072);
                        output.Flush(true);
                    }
                    Require(Verify(stage)==pool,SourceError);
                    CheckTarget(home,d);
                    Require(Modern(d)==modern,ReviewVise);
                    if(modern)Require(ModernRoot(d)=="",Occupied);
                    if(modern||d.directVise)Require(!Directory.Exists(Join(root,@"data\ttdb"))&&!Has(root,Master),Occupied);
                    Require(!Exists(root),Occupied);
                    Folder(root,Path.GetDirectoryName(Vehicles));
                    Require(!Exists(root) && Local(stage)!="" && !TrialBusy(),Vice.Close);
                    File.Move(stage,dest);
                    created=false;
                    Require(Exists(root),Unsafe);
                    Require(Verify(dest)==pool,Occupied);
                    if(modern)Require(Same.Equals(root,ModernRoot(d)),Occupied);
                } catch(IOException e) {
                    throw new InvalidOperationException("无法准备独立车辆贴图库，请检查剩余空间和目录占用。"+e.Message,e);
                } finally {
                    if(created && IsFile(stage))File.Delete(stage);
                }
            }
        }
    }
}
