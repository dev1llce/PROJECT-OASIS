using System;
using System.IO;

namespace Workshop {
    internal static partial class Profile {
        internal static Action<string,string> BadgeLaunch=null;
        static bool KnownBadgePlugin(string root,string file){
            return Same.Equals(file,Join(root,@"plugins\workshop-badges.asi")) && Local(file)!="" &&
                Vice.Digest(Vice.Read(file,1024*1024))=="FA9093D721291FA73FC0A3A545FBAC57920AAEF91B0DE99B286295B5E1015F7D";
        }
        internal static void CheckBadgeTarget(string home,string root,bool prepare){
            var d=Confirmed(home);
            if(d!=null&&d.directVise){
                Require(!String.IsNullOrEmpty(DirectGame(home,root)),
                    "带贴图的车包需要选择匹配的 1.0.2.1 游戏目录，并使用标准 VISE 目录。");
                Originals.CheckDirectBadges(home,d,prepare);
                return;
            }
            Require(d!=null&&Same.Equals(root,d.pair.runner)&&d.ready&&d.compatible,"请先确认独立试车环境。");
            Originals.CheckBadges(home,d,prepare);
        }
        static partial class Originals {
            // Detect obsolete, incompatible texture providers. Never load them.
            internal const string Dep=@"plugins\roma-deps.asi";
            internal const string Obsolete=@"plugins\workshop-combined.asi";
            static void CheckTextureConflict(string root){
                Require(!Has(root,@"plugins\texswap.asi"),
                    LocalText("texswap.asi 与 vise-textures.asi 不能同时启用。请先检查插件，原文件已保留。",
                        "texswap.asi and vise-textures.asi cannot run together. Check your plugins. Existing files were kept."));
            }
            internal static void CheckDirectBadges(string home,Report d,bool prepare){
                string root=d.pair.runner;
                var vfs=new GarageStream(root,true);
                Require(vfs.Ready&&vfs.HasTextures&&Same.Equals(vfs.PluginRoot,Join(root,"plugins")),
                    "带贴图的车包需要 plugins 目录中的 vise-textures.asi。");
                var release=vfs.Release;
                Require(release!=null&&release.Matches(root,"vise_core.dll")&&release.Matches(root,"plugins/vise-textures.asi"),
                    LocalText("贴图插件与 VISE 核心不是同一套已验证的组件。","The texture plugin and VISE core do not match a supported set."));
                Require(!Has(root,Dep)&&!Has(root,Obsolete),
                    "当前目录已有其他贴图组件，请先检查冲突。");
                CheckTextureConflict(root);
                if(prepare)TexturePools.Prepare(home,d);
                else TexturePools.Preflight(d);
            }
            internal static void CheckBadges(string home,Report d,bool prepare){
                ValidateRoot(home,d);
                RequireStandalone(d.pair.runner);
                var release=ViseCatalog.Get(d.viseVersion);
                foreach(string asset in Engine)
                    Require(release!=null&&release.Matches(d.pair.runner,asset),
                        LocalText("组件与当前 VISE 版本不匹配。","Component does not match the selected VISE version. ")+asset);
                Require(!Has(d.pair.runner,Dep)&&!Has(d.pair.runner,Obsolete),"其他贴图组件可能冲突，请先用原版工坊停用旧车包。");
                CheckTextureConflict(d.pair.runner);
                if(prepare)TexturePools.Prepare(home,d);
                else TexturePools.Preflight(d);
            }
        }
    }
}
