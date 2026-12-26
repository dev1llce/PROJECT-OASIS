using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Workshop {
    internal static partial class Profile {
        // Only an in-process staging operation can provision a new copy.
        // No persisted marker, launcher setting or UI value grants this access.
        [ThreadStatic] static ComponentStage componentStage;
        const string StageError="组件只能安装到工坊正在创建的独立副本。";
        sealed class ComponentStage : IDisposable {
            internal readonly string Home, Root;
            internal readonly ViseRelease Release;
            readonly FileStream guard;
            internal ComponentStage(string home,string stage,string root,ViseRelease release) {
                Guid id;
                Require(release!=null && componentStage==null && Local(home)!="" && Same.Equals(Local(home),home) &&
                    Same.Equals(Local(stage),stage) && Same.Equals(Path.GetDirectoryName(stage),Join(home,"drives")) &&
                    Same.Equals(Path.GetExtension(stage),".tmp") &&
                    Guid.TryParseExact(Path.GetFileNameWithoutExtension(stage),"N",out id) &&
                    Same.Equals(root,Join(stage,"bin")) && Same.Equals(Local(root),root) && Directory.Exists(root),StageError);
                Home=home;Root=root;Release=release;
                GarageFile.Safe(root);
                guard=new FileStream(Join(root,".oasis-components-"+Guid.NewGuid().ToString("N")),
                    FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
                componentStage=this;
            }
            internal void Check(string root) {
                Require(componentStage==this && Same.Equals(root,Root) && Same.Equals(Local(root),Root) &&
                    Vice.SingleFile(guard) && Directory.Exists(root),StageError);
                GarageFile.Safe(root);
            }
            public void Dispose(){
                if(componentStage==this)componentStage=null;
                guard.Dispose();
            }
        }
        static IDisposable HostComponentStage(string home,string stage,string root,ViseRelease release) {
            return new ComponentStage(home,stage,root,release);
        }
        // A source may be incomplete. Never use the manifest of one version
        // to complete a set of binaries belonging to another version.
        static ViseRelease ManagedVise(string root) {
            Require(Local(root)!="" && Directory.Exists(root),ReviewVise);
            var release=ViseCatalog.Detect(root);
            foreach(var name in HostParts.Files){
                var path=Join(root,name);
                GarageFile.Safe(path);
                // A stock launcher may carry an unrelated controller proxy.
                // In a blank source it is ignored, never copied to the stage.
                if(release==null && name=="xinput1_4.dll")continue;
                // A recognized old host may have only the two manifest fields.
                // New copies must still receive the official, pinned manifest.
                if(name=="vise-bundle.json" && release==ViseCatalog.Legacy)continue;
                Require(!Directory.Exists(path) && (!File.Exists(path) || release!=null && release.Matches(root,name)),
                    LocalText("VISE 组件与版本不匹配，已保留原文件。请检查 ",
                        "VISE component mismatch. The original files were preserved. Check ")+name);
            }
            return release??ViseCatalog.Latest;
        }
        static class HostParts {
            // ViceHook and the workshop F4 menu are supplied separately by
            // Setup.MenuFiles. Do not expand the bundle's mods directory.
            internal static readonly string[] Files={
                "vise-bundle.json","vise_core.dll","xinput1_4.dll",
                @"profiles\1.0.2.1.json",@"profiles\natives.1.0.2.1.json",
                @"plugins\vise-vfs.asi",@"plugins\vise-textures.asi",@"plugins\vise-menu.asi"
            };
            // Legacy copies may have no texture/menu plugin or local profiles.
            // Verify the boot chain and every optional part that is present.
            internal static bool MenuRuntime(string root,ViseRelease release){
                if(release==null)return false;
                foreach(var name in Files){
                    var path=Join(root,name);
                    if(name=="vise-bundle.json" && release==ViseCatalog.Legacy && Has(root,name) &&
                        ViseCatalog.Detect(root)==release)continue;
                    if(name=="vise-bundle.json" || name=="vise_core.dll" || name=="xinput1_4.dll" ||
                       name==@"plugins\vise-vfs.asi" || File.Exists(path) || Directory.Exists(path)){
                        if(!release.Matches(root,name))return false;
                    }
                }
                return true;
            }
            internal static bool Complete(string root,ViseRelease release){
                return Files.All(name=>(Optional(name) && !File.Exists(Join(root,name)) && !Directory.Exists(Join(root,name)))
                    || release.Matches(root,name));
            }
            internal static Dictionary<string,string> Vise(ViseRelease release){
                var files=new Dictionary<string,string>(Same){
                    {@"licenses\VISE.txt","F2ABFC0F7F7168FFC35149304D20099C85CBE78C48BD64DD51B91775611E0C15"},
                    {@"licenses\vicehook.txt","1BA47B69DCB204CBC3471B184AEDB20EF7C903FA9DAE8D0B449A8246BD106868"},
                    {@"licenses\Luau.txt","C7C6F287CC2594EEC205AAC1A5561D2A9D12C375483AFF6B32F379DA99544F84"}
                };
                foreach(var name in Files)files.Add(name,release.Hash(name));
                return files;
            }
            internal static readonly Dictionary<string,string> D3D=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                {@"D3D12\D3D12Core.dll",Setup.D3DCoreHash},
                {@"D3D12\LICENSE.txt",Setup.D3DLicenseHash},
                {@"D3D12\LICENSE-CODE.txt","903DF5512F7D02609FED0C780A9B704F5A3EEB6E4D84EBE42A29845C81899A3C"}
            };
            internal static bool Optional(string name){
                return name.StartsWith(@"licenses\",StringComparison.OrdinalIgnoreCase) ||
                    Same.Equals(name,@"plugins\vise-menu.asi") || Same.Equals(name,@"D3D12\LICENSE-CODE.txt");
            }
            internal static void Provision(ComponentStage stage,string key,Dictionary<string,string> files) {
                var root=stage.Root;
                var missing=files.Keys.Where(name=>!Has(root,name)).ToArray();
                if(missing.All(Optional))return;
                FreshPackage(stage.Home,key,zip=>{
                    var created=new List<string>();
                    foreach(var name in missing){
                        stage.Check(root);
                        var entry=key=="vise"?stage.Release.Root+name.Replace('\\','/'):
                            name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)?"build/native/bin/x64/D3D12Core.dll":Path.GetFileName(name);
                        GarageFile.Safe(Join(root,name));
                        FreshEntry(zip,entry,root,name,created);
                        Require(Setup.Valid(Join(root,name),files[name]),"独立副本组件校验失败。"+name);
                    }
                },stage.Release);
            }
        }
        // Only pinned files are eligible. Never clone the source's plugin tree,
        // native mods, scripts or INI settings into the new profile.
        static IEnumerable<string> HostComponentFiles(string source,ViseRelease release,bool addD3D=true) {
            Require(Local(source)!="" && Directory.Exists(source),"请选择本机运行目录。");
            foreach(var file in HostParts.Vise(release))
                if(Setup.Valid(Join(source,file.Key),file.Value))yield return file.Key;
            if(addD3D)foreach(var file in HostParts.D3D)
                if(Setup.Valid(Join(source,file.Key),file.Value))yield return file.Key;
        }
        static bool HostMenuReady(string root,bool allowPrior=false) {
            var dir=Join(root,"mods");
            try {
                return !Has(root,Vice.Hook) && !Has(root,Vice.Menu) && !Has(dir,"ViceHook.ini") &&
                    !Has(Join(dir,".disabled"),Vice.Hook) && !Has(Join(dir,".disabled"),Vice.Menu) &&
                    (Setup.Valid(Join(dir,Vice.Menu),Setup.MenuHash) ||
                        (allowPrior && Setup.Valid(Join(dir,Vice.Menu),Setup.PriorWorkshopMenu))) &&
                    Setup.Valid(Join(dir,Vice.Hook),Setup.HookHash) &&
                    Vice.Read(Join(dir,Vice.SettingsFile),65536,true).Length>0 &&
                    !Directory.EnumerateFileSystemEntries(dir,"Vice*.disabled").Any();
            } catch(SystemException){return false;}
        }
        static void HostComponents(string root,bool addD3D,bool addMenu) {
            var stage=componentStage;
            Require(stage!=null,StageError);
            stage.Check(root);
            var mods=Join(root,"mods");
            var configs=ManagedViseConfigs();
            var vise=HostParts.Vise(stage.Release);
            const string conflict="独立副本中已有不匹配的组件或设置，未覆盖。";
            bool installed=HostMenuReady(root);
            Require(!HostDiscovery.Busy(root),"请先退出使用此副本的游戏。");
            Require(HostDiscovery.RunnerFilesAt(root,"").Length==1 && !Has(root,Master)&&!Has(root,"workshop-profile.json")&&
                !Has(root,"workshop-originals-v1.json")&&!Has(root,"workshop-originals-pending.json")&&
                !Directory.EnumerateFiles(root,"native*.json").Any(),StageError);
            foreach(string name in new[]{Vice.Hook,Vice.Menu,@"plugins\vise-vfs.ini","WorkshopVehicles","scripts"}){
                var path=Join(root,name);
                GarageFile.Safe(path);
                Require(!File.Exists(path)&&!Directory.Exists(path),conflict+name);
            }
            foreach(var pair in vise.Concat(HostParts.D3D)){
                var path=Join(root,pair.Key);
                GarageFile.Safe(path);
                Require(!Directory.Exists(path)&&(!File.Exists(path)||Setup.Valid(path,pair.Value)),conflict+pair.Key);
            }
            foreach(var pair in configs){
                var path=Join(root,pair.Key);
                GarageFile.Safe(path);
                Require(!Directory.Exists(path)&&(!File.Exists(path)||Setup.Valid(path,Vice.Digest(Utf8.GetBytes(pair.Value)))),conflict+pair.Key);
            }
            foreach(var dir in new[]{"plugins","mods"}){
                string path=Join(root,dir);
                GarageFile.Safe(path);
                if(!Directory.Exists(path))continue;
                foreach(var item in Directory.EnumerateFileSystemEntries(path)){
                    GarageFile.Safe(item);
                    var name=Path.GetFileName(item);
                    if(dir=="plugins"&&vise.ContainsKey(Join(dir,name)))continue;
                    if(dir=="mods"){
                        if(installed&&new[]{Vice.Hook,Vice.Menu,Vice.SettingsFile}.Contains(name,Same))continue;
                        if((Same.Equals(name,"stream")||Same.Equals(name,"rpf"))&&Directory.Exists(item)&&
                            !Directory.EnumerateFileSystemEntries(item).Any())continue;
                    }
                    throw new InvalidOperationException(conflict+name);
                }
            }
            var menu=addMenu&&!installed?Setup.MenuFiles():null;
            foreach(string dir in new[]{"plugins","profiles","licenses",@"mods\rpf",@"mods\stream"}){
                GarageFile.Safe(Join(root,dir));Folder(root,dir);
            }
            if(addD3D){Folder(root,"D3D12");HostParts.Provision(stage,"d3d",HostParts.D3D);}
            HostParts.Provision(stage,"vise",vise);
            stage.Check(root);
            foreach(var pair in configs){
                var path=Join(root,pair.Key);
                if(!IsFile(path)){
                    GarageFile.Safe(path);
                    var bytes=Utf8.GetBytes(pair.Value);
                    using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        file.Write(bytes,0,bytes.Length);file.Flush(true);
                    }
                }
                Require(Setup.Valid(path,Vice.Digest(Utf8.GetBytes(pair.Value))),conflict+pair.Key);
            }
            if(menu!=null)Vice.Publish(mods,menu,()=>stage.Check(root),true);
            stage.Check(root);
            foreach(var pair in vise.Concat(HostParts.D3D)){
                if(!addD3D && HostParts.D3D.ContainsKey(pair.Key))continue;
                if(!HostParts.Optional(pair.Key)||Has(root,pair.Key))
                    Require(Setup.Valid(Join(root,pair.Key),pair.Value),conflict+pair.Key);
            }
            var stream=new GarageStream(root,true);
            Require(stream.Ready&&stream.HasTextures&&stream.AddonIssue==""&&stream.BundleVersion==stage.Release.Version&&
                Same.Equals(stream.PluginRoot,Join(root,"plugins"))&&Same.Equals(stream.Root,Join(mods,"stream"))&&
                Same.Equals(stream.ModsRoot,Join(mods,"rpf")),"独立副本的 VISE 加载目录未通过检查。");
            Require(!addMenu||HostMenuReady(root),"独立副本的 ViceHook 和 F4 菜单未通过检查。");
        }
    }
}
