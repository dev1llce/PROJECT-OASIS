using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Workshop {
  // Only data from this local build's verified originals is copied. A package
  // can supply nine bounded offsets in mm and a front-entry flag, never rows.
  internal static class GarageTransport {
    internal const string LayoutFile="vehiclelayoutinfo.zmt",SeatFile="vehicleseataniminfo.zmt",EntryFile="vehicleentrypointaniminfo.zmt";
    internal const string Error="独立乘员或进出位置无法验证。请检查游戏版本或重新制作车包。";
    static void Need(bool ok){GarageNames.Require(ok,Error);}
    static readonly int[] Range={220,350,250,220,350,250,1,350,500,300};
    internal static int[] Parse(Map doc,bool addon){
      object raw;
      if(!doc.TryGetValue("transport",out raw)||raw==null)return null;
      var a=raw as object[];Need(a!=null&&a.Length==10&&a.All(x=>x is int));
      var m=a.Cast<int>().ToArray();Check(m,addon);return m;
    }
    internal static void Check(int[] m,bool addon){
      if(m==null)return;
      Need(addon&&m.Length==10&&m[6]>=0&&m.Select((x,i)=>x>=-Range[i]&&x<=Range[i]).All(x=>x)&&
        (m[6]==1||m.Skip(7).All(x=>x==0))&&m.Any(x=>x!=0));
    }
    internal static bool Same(int[] a,int[] b){return a==null?b==null:b!=null&&a.SequenceEqual(b);}
    internal static bool FileName(string f){return f==LayoutFile||f==SeatFile||f==EntryFile;}
    // The original names are for reading pre-0.9.5 manifests only. Startup
    // aliases must be distinct from all global PSIN dictionaries.
    internal static string Alias(string table){
      Need(FileName(table));
      return table==SeatFile?"vishvaseats":table==EntryFile?"vishvaentries":"vishvalayouts";
    }
    internal static IEnumerable<string> Ordered(IEnumerable<GarageCar> cars){
      var use=new HashSet<string>(cars.SelectMany(car=>Files(car.Current.Transport)));
      return new[]{SeatFile,EntryFile,LayoutFile}.Where(use.Contains);
    }
    internal static IEnumerable<string> Files(int[] m){
      if(m==null)yield break;
      yield return LayoutFile;
      if(m.Take(6).Any(x=>x!=0))yield return SeatFile;
      if(m[6]!=0)yield return EntryFile;
    }
    internal static uint? PrivateKey(GarageCar car){
      return car.Current.Transport==null?(uint?)null:GarageNames.Meta("vishva_"+car.Id+"_layout");
    }
    static uint U(byte[] b,int p){return BitConverter.ToUInt32(b,p);}
    static int W(byte[] b,int p){return BitConverter.ToUInt16(b,p);}
    static ulong Q(byte[] b,int p){return BitConverter.ToUInt64(b,p);}
    static byte[] Part(byte[] b,int p,int n){var d=new byte[n];Buffer.BlockCopy(b,p,d,0,n);return d;}
    static int Align(int n){return (n+15)&~15;}
    static uint Big(byte[] b,int p){return (uint)(b[p]<<24|b[p+1]<<16|b[p+2]<<8|b[p+3]);}
    static uint Sum(byte[] b){
      unchecked {
        uint x=0x3fac7125;
        for(int i=0;i<b.Length;i++){
          int v=i>=b.Length-12&&i<b.Length-4?0:(sbyte)b[i];
          x=(x+(uint)v)*1025u;x^=x>>6;
        }
        x*=9;return (x^(x>>11))*32769u;
      }
    }
    static byte[] Read(Stream file,int start,int n,string digest,params int[] chunks) {
      var data=new byte[n];int pos=0;
      foreach(int c in chunks){
        var bytes=new byte[c];file.Position=start;
        for(int i=0;i<c;){int k=file.Read(bytes,i,c-i);Need(k>0);i+=k;}
        start+=Align(c);int stop=Math.Min(n,pos+65536);
        if(c==stop-pos){bytes.CopyTo(data,pos);pos=stop;continue;}
        using(var z=new DeflateStream(new MemoryStream(bytes,2,c-6,false),CompressionMode.Decompress)){
          while(pos<stop){int k=z.Read(data,pos,stop-pos);Need(k>0);pos+=k;}
          Need(z.ReadByte()==-1);
        }
      }
      Need(pos==n&&GarageFile.Hash(data)==digest);return data;
    }
    sealed class Table {
      readonly byte[][] block;
      internal readonly Dictionary<uint,int> rows=new Dictionary<uint,int>();
      readonly int pool,step;
      internal Table(byte[] b,int count,int rowPool,int width){
        int hdr=Align(8+16*count),tail=(int)Big(b,4),root=count,refs=count-1;
        pool=rowPool;step=width;
        Need(Big(b,0)==0x5053494e&&Big(b,b.Length-20)==0x43484b53&&Big(b,b.Length-12)==b.Length&&Big(b,b.Length-8)==Sum(b));
        block=new byte[count+1][];int next=hdr;
        for(int j=1;j<=count;j++){
          int h=8+(j-1)*16,len=checked((int)U(b,h+4));
          Need(Q(b,h+8)==0xaaaaaaaaaaaaaaaaUL&&len<=tail-next);
          block[j]=Part(b,next,len);next+=Align(len);
          if(U(b,h)==7)refs=j;
        }
        Need(next==tail&&block[root].Length==56&&Q(block[root],48)==(ulong)refs);
        int total=checked((int)U(block[root],40));
        Need(U(block[root],44)==total&&total*step==block[pool].Length&&total*8==block[refs].Length);
        for(int i=0;i<total;i++){
          Need(Q(block[refs],8*i)==Address(pool,i*step));
          rows.Add(U(block[pool],i*step+8),i*step);
        }
      }
      static ulong Address(int j,int p){return (ulong)(uint)j|((ulong)(uint)p<<20);}
      internal byte[] Slice(byte[] record,int at,int j,int n){
        ulong ptr=Q(record,at);
        Need((ptr&0xfffff)==(ulong)j&&n>0);
        int pos=checked((int)(ptr>>20));Need(pos<=block[j].Length-n);
        return Part(block[j],pos,n);
      }
      internal byte[] Row(uint tag){Need(rows.ContainsKey(tag));return Part(block[pool],rows[tag],step);}
    }
    // Verify that the native layout has a driver seat reachable through an entry point.
    internal static Dictionary<string,uint> NativeLayouts(string game,GarageCar[] cars){
      var layouts=new Dictionary<string,uint>();
      var path=Path.Combine(game,"packs.rpf");GarageFile.Safe(path);
      using(var f=File.OpenRead(path)){
        Need(f.Length==4798213264L);
        var l=Layouts(f);var s=SeatInfo(f);var a=SeatAnimations(f);var e=DoorInfo(f);var g=DoorAnimations(f);
        foreach(var donor in cars.Select(c=>c.Current.Donor??"phoenix").Distinct()){
          uint id=GarageMainDefinition.Layout(game,donor);
          var row=l.Row(id);
          int seats=W(row,24),doors=W(row,40);
          Need(seats>0&&seats==W(row,26)&&doors>0&&doors==W(row,42));
          var positions=l.Slice(row,16,7,seats*32);var entries=l.Slice(row,32,1,doors*24);
          var drivers=new HashSet<uint>();
          for(int j=0;j<positions.Length;j+=32){
            uint seat=U(positions,j);
            if(U(s.Row(seat),16)!=0xd4d2e46a)continue;
            Need(a.rows.ContainsKey(U(positions,j+4)));
            drivers.Add(seat);
          }
          bool accessible=false;
          for(int j=0;j<entries.Length;j+=24){
            int count=W(entries,j+16);
            if(count==0||U(e.Row(U(entries,j)),16)!=0x6801c9cc)continue;
            Need(count==W(entries,j+18)&&g.rows.ContainsKey(U(entries,j+4)));
            var links=l.Slice(entries,j+8,3,count*8);
            for(int k=0;k<links.Length;k+=8)if(drivers.Contains(U(links,k+4)))accessible=true;
          }
          Need(id!=0&&drivers.Count==1&&accessible);
          layouts.Add(donor,id);
        }
      }
      return layouts;
    }
    static Table Layouts(Stream f){
      return new Table(Read(f,145313792,207392,"b35bb55169af5f1714398495168565e5bd69c73b996a92b5f1b7e570d66f32e4",18620,41669,65536,10777),9,2,160);
    }
    static Table SeatAnimations(Stream f){
      return new Table(Read(f,145453056,123624,"408db69b3318039c30c4a79dd32a8cb4170584a015afe7b5ddfad1be591a3d79",7293,32187),5,3,192);
    }
    static Table SeatInfo(Stream f){
      return new Table(Read(f,145494016,83432,"a8a6fea13561937f99a9ef7059d85ea107f6589d017eedf6ed56681309e08f1e",4466,12347),5,4,208);
    }
    static Table DoorAnimations(Stream f){
      return new Table(Read(f,145178624,238880,"3bdff5a30dccb7323503a3468f027fc9313865bc09e9b3399fa08f051e1437be",7152,6636,7509,37623),7,4,208);
    }
    static Table DoorInfo(Stream f){
      return new Table(Read(f,145240064,105256,"671d42437889c6142d75ca72b8e8be2cb417478aaa253ab926443579102f2154",8488,38392),4,1,88);
    }
  }
}
