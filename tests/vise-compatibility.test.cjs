'use strict';
// Both suites run without the game, a live launcher, an installed garage or network access.
const {test}=require('node:test'), fs=require('node:fs'), path=require('node:path');
const assert=require('node:assert/strict'), {execFileSync}=require('node:child_process');
const root=path.resolve(__dirname,'..');
test('signed VISE catalog, rollback, isolated provisioning and existing garage checks',
 {skip:process.platform!=='win32'},t=>{
  const sdk='desktop/vendor/sdk/lib/net462/Microsoft.Web.WebView2.';
  const refs=['System','System.Core','System.Xml','System.Web.Extensions','System.Windows.Forms',
    'System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','Microsoft.CSharp',sdk+'Core',sdk+'WinForms'];
  const csc=path.join(process.env.WINDIR,'Microsoft.NET/Framework64/v4.0.30319/csc.exe');
  const dir=fs.mkdtempSync(path.join(__dirname,'vise-check-'));
  try{
    const source=fs.readFileSync(path.join(root,'desktop/OasisUpdates.cs'),'utf8');
    const pin=/const string PublicKey="[A-Za-z0-9+/=]+";/;
    assert.match(source,pin);
    // Build only this test executable against an ephemeral, non-publisher key.
    const updater=path.join(dir,'OasisUpdates.cs');
    fs.writeFileSync(updater,source.replace(pin,'static readonly string PublicKey=ViseTestKey.Public;'));
    const files=fs.readdirSync(path.join(root,'desktop')).filter(p=>p.endsWith('.cs')&&p!=='OasisUpdates.cs');
    // Keep the two builds separate while Windows releases the first executable.
    function compile(updates,exe){
      execFileSync(csc,['/nologo','/platform:x64','/target:exe','/codepage:65001','/optimize+',
      '/out:'+exe,'/main:Workshop.Profile','/win32manifest:desktop/app.manifest',
      ...refs.map(r=>'/reference:'+r+'.dll'),...files.map(n=>path.join('desktop',n)),updates,
      path.join('tests','ViseCompatibility.cs')],{cwd:root,windowsHide:true,stdio:'inherit'});
    }
    const signed=path.join(dir,'VerifyCatalog.exe');
    compile(path.join('desktop','OasisUpdates.cs'),signed);
    execFileSync(signed,[path.join(root,'compatibility','vise-compatibility.json')],{cwd:dir,windowsHide:true,stdio:'inherit'});
    const exe=path.join(dir,'ViseCompatibility.exe');
    compile(updater,exe);
    for(const k of ['OASIS_TEST_VISE_090','OASIS_TEST_VISE_101']){
      if(process.env[k])assert(fs.existsSync(process.env[k])&&path.isAbsolute(process.env[k]),k);
      else t.diagnostic(k+' not supplied. The optional official ZIP case for this version will not run.');
    }
    execFileSync(exe,[],{cwd:dir,windowsHide:true,stdio:'inherit'});
  }finally{
    assert.equal(path.dirname(fs.realpathSync(dir)),fs.realpathSync(__dirname));
    assert.match(path.basename(dir),/^vise-check-[a-zA-Z0-9]{6}$/);
    fs.rmSync(dir,{recursive:true,maxRetries:3});
  }
});
