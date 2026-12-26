'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
const {vise}=require('../native3/workshop.cjs');
const build='1.0.2.1',future='1.2.3',id='test_version',route='addon';
const source=file=>fs.readFileSync(path.join(__dirname,'../src',file+'.js'),'utf8');
const log=(version,game=build)=>"[INFO] vise_core bootstrap started; version="+version+"; root=fixture\n"+
  "[INFO] matched target image: build='"+game+"' executable='game'\n";
const versionRow=report=>report.checks.find(c=>c.title==='运行版本');
test('zero reads requires a current vehicle pool status after expansion, later reads supersede it',()=>{
  const keys=['FFFF000000000001','FFFF000000000002'];
  const marker='[INFO] [vise-textures] status: [data\\ttdb\\vehicles\\ttdb_vehicles.ttpf: index not read yet, table NOT swapped, 0 reads]';
  const directory=['[INFO] [vw-badges] stage=ready version=1.0.0 rows=3',
    '[INFO] [vw-badges] stage=directory model='+id+'_hi diffuse='+keys[0]+' normal='+keys[1],
    ...keys.map(k=>'[INFO] [vise-textures] adding '+k+' (texture 777) from '+k+'.dgtex: 16777216 bytes at address 0')];
  const expansion='[INFO] [vw-badges] stage=expanded model='+id+' raw=1 expanded=1 mismatches=0';
  const warns=rows=>vise.logs({id,route,text:log('1.0.1')+directory.concat(rows).join('\n')}).checks
      .some(c=>c.title==='车辆贴图池未切换');
  assert(warns([expansion,marker]));
  assert(!warns([marker,expansion]));
  assert(!warns([expansion,marker.replace('ttdb_vehicles','ttdb_props')]));
  assert(!warns([expansion,marker,'[INFO] [vise-textures] read '+keys[0]+': bytes 0-4194304 of its data']));
  assert(!warns([expansion,marker,marker.replace('NOT swapped','swapped')]));
});
const inspect=(api,version,extra={})=>api.inspect({id,route,files:[
  new File([JSON.stringify({version,target_build:build,platform:'windows-x64',...extra})],'vise-bundle.json')
]});

test('offline manifest accepts only the exact built-in game and VISE pairs',async()=>{
  for(const version of ['0.9.0','1.0.1']){
    assert.equal(vise.supportsOffline(version,build),true);
    assert.equal(versionRow(await inspect(vise,version)).level,'pass');
    assert.equal(vise.supportsOffline(version,'1.0.2.2'),false);
    assert.equal(versionRow(await inspect(vise,version,{target_build:'1.0.2.2'})).level,'error');
    const other=await inspect(vise,version,{platform:'linux-x64'});
    assert(other.checks.some(c=>c.title==='平台不匹配'&&c.level==='error'));
  }
  for(const version of [future,'1.0.1-beta','1.0.1.0','v1.0.1','0.9.10','0.9.0 ',['1.0.1'],null,undefined]){
    assert.equal(vise.supportsOffline(version,build),false);
    const report=await inspect(vise,version,{viseVersions:[future],abi:'1.10'});
    assert(report.checks.some(c=>c.level==='error'&&/运行版本|清单检查失败/.test(c.title)));
  }
});

test('the garage CLI validates both versions while retaining legacy profile guards',t=>{
  const {checkRunner}=require('../native3/garage-group.cjs');
  const root=fs.mkdtempSync(path.join(require('node:os').tmpdir(),'oasis-vise-'));
  t.after(()=>fs.rmSync(root,{recursive:true,force:true}));
  const home=path.join(root,'VI-Vehicle-Workshop'),runner=path.join(home,'drives','test.vi');
  const game=path.join(root,'game'),data=path.join(runner,'data'),cache=path.join(runner,'cache');
  const put=(name,value)=>fs.writeFileSync(path.join(runner,name),JSON.stringify(value));
  fs.mkdirSync(runner,{recursive:true});
  fs.writeFileSync(path.join(home,'workshop-profile-v1.json'),JSON.stringify({runner,game,data,cache}));
  put('workshop-profile.json',{version:1});
  put('launcher-config.json',{paths:{gameDir:game,modsDir:path.join(runner,'mods'),dataDir:data,cacheDir:cache}});
  const check=(version,extra={})=>{
    put('vise-bundle.json',{version,target_build:build,...extra});
    checkRunner(runner,game);
  };
  check('0.9.0');
  assert.throws(()=>check('1.0.1'),/Unsupported VISE platform/);
  for(const version of ['0.9.0','1.0.1']){
    check(version,{platform:'windows-x64'});
    assert.throws(()=>check(version,{platform:'linux-x64'}),/Unsupported VISE platform/);
    assert.throws(()=>check(version,{target_build:'1.0.2.2'}),/Unsupported VISE or game version/);
  }
  assert.throws(()=>check(future,{viseVersions:[future]}),/Unsupported VISE or game version/);
  put('workshop-originals-v1.json',{old_car:'enabled'});
  assert.throws(()=>check('1.0.1',{platform:'windows-x64'}),/Legacy garage/);
});

test('only the latest log session counts, with no release-prefix or build-prefix matches',()=>{
  for(const version of ['0.9.0','1.0.1']){
    const read=vise.logs({id,route,text:log(future)+log(version)});
    assert.equal(read.sessions,2);
    assert.equal(versionRow(read).level,'pass');
    assert.equal(read.registration,undefined);
    assert.equal(versionRow(vise.logs({id,route,text:log(version)+log(version+'-rc')})).level,'error');
    assert.equal(versionRow(vise.logs({id,route,text:log(version,build+'-beta')})).level,'error');
    assert.equal(vise.versionCheck(version).level,'info');
  }
});

// Run the real WebView bootstrap against a deterministic app.start fixture.
async function bootstrap(viseVersions,locale='en',origin='https://vi.workshop.invalid'){
  const VW={vise:{...vise},i18n:{locale},ui:{$:()=>({}),esc:String,toast:assert.fail}};
  let start,receive;
  const webview={addEventListener:(_,fn)=>{receive=fn},postMessage:raw=>{
    const {id,method}=JSON.parse(raw);
    assert(['app.start','profile.current'].includes(method));
    const value=method==='app.start'?{mode:'home',viseVersions}:{};
    receive({data:JSON.stringify({id,ok:true,value})});
  }};
  const document={addEventListener:(_,fn)=>{start=fn},body:{append(){}},createElement:()=>({addEventListener(){}})};
  const context=vm.createContext({VW,document,location:{origin},chrome:{webview},
    window:{addEventListener(){}},setTimeout:fn=>fn(),TextDecoder});
  for(const file of ['vise/03-inspect','vise/04-logs','desktop/00-bridge','desktop/01-window','desktop/02-choices'])
    vm.runInContext(source(file),context);
  start?.();
  await new Promise(resolve=>setImmediate(resolve));
  return VW;
}

test('only the desktop startup snapshot extends preflight and never extends offline tools',async()=>{
  const versions=['0.9.0','1.0.1',future];
  const V=await bootstrap(versions);
  assert(Object.isFrozen(V.desktop.viseVersions));
  assert.throws(()=>{V.desktop.viseVersions=['7.8.9']});
  assert.equal(versionRow(await inspect(V.vise,future)).level,'pass');
  assert.equal(versionRow(V.vise.logs({id,route,text:log(future)})).level,'pass');
  assert.equal(V.vise.supportsOffline(future,build),false);
  assert.equal(V.vise.versionCheck(future,'1.0.2.2').level,'error');
  assert.equal((await bootstrap(versions,'en','https://example.com')).vise.versionCheck(future,build).level,'error');
  for(const malformed of [undefined,[],future,[future,'*']]){
    const fallback=await bootstrap(malformed);
    assert.equal(fallback.vise.versionCheck('0.9.0',build).level,'pass');
    assert.equal(fallback.vise.versionCheck(future,build).level,'error');
  }
});

test('trial prompts show the proposed kit version in either language without assuming a source version',async()=>{
  for(const locale of ['en','zh-CN']){
    const {desktop:{trial}}=await bootstrap(['0.9.0','1.0.1'],locale);
    for(const viseVersion of ['0.9.0','1.0.1'])for(const needD3D of [true,false]){
      const note=trial.packageNote({viseVersion,needD3D});
      assert(note.includes('VISE '+viseVersion));
      assert.equal(/\p{Script=Han}/u.test(note),locale!=='en');
      assert.equal(note.includes('F4'),needD3D);
    }
    assert.equal(trial.viseLabel({}),'VISE');
    assert.equal(trial.viseLabel({viseVersion:'<bad>'}),'VISE');
  }
});

test('translated preflight reports preserve the exact configured versions',async()=>{
  const VW={localeEntries:require('../tools/locale.cjs')()};
  vm.runInNewContext(source('locale/runtime'),{VW,__VI_SYSTEM_LANGUAGE:'en'});
  const {text}=VW.i18n;
  const desktop=await bootstrap(['0.9.0','1.0.1',future]);
  for(const api of [vise,desktop.vise]){
    const unsupported=text(api.versionCheck('2.0.0',build).detail);
    assert.doesNotMatch(unsupported,/\p{Script=Han}/u);
    assert.match(unsupported,/VISE 2\.0\.0 .+ 0\.9\.0 \/ 1\.0\.1/);
    assert.equal(unsupported.includes(future),api===desktop.vise);
    const missing=await inspect(api,undefined);
    assert.doesNotMatch(text(missing.checks.find(c=>c.title.endsWith('清单检查失败')).detail),/\p{Script=Han}/u);
  }
});
