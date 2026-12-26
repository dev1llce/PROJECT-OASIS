'use strict';
const test=require('node:test'),assert=require('node:assert/strict');
const fs=require('node:fs'),os=require('node:os'),path=require('node:path');
const {execFileSync}=require('node:child_process');

test('VISE 0.9.0 and 1.0.1 texture lookup, shadowing and read-only path checks',{skip:process.platform!=='win32'},t=>{
  const root=path.resolve(__dirname,'..');
  const compiler=path.join(process.env.WINDIR,'Microsoft.NET/Framework64/v4.0.30319/csc.exe');
  const sdk='desktop/vendor/sdk/lib/net462/Microsoft.Web.WebView2.';
  const refs=['System','System.Core','System.Xml','System.Web.Extensions','System.Windows.Forms',
    'System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','Microsoft.CSharp',sdk+'Core',sdk+'WinForms'];
  const base=fs.realpathSync(os.tmpdir()),dir=fs.mkdtempSync(path.join(base,'otp-'));
  try{
    const exe=path.join(dir,'TexturePaths.exe');
    execFileSync(compiler,['/nologo','/platform:x64','/target:exe','/codepage:65001','/out:'+exe,
      '/main:Workshop.Profile',...refs.map(r=>'/reference:'+r+'.dll'),path.join('desktop','*.cs'),path.join('tests','TexturePaths.cs')],
      {cwd:root,windowsHide:true,stdio:'inherit'});
    const target=path.join(dir,'target');
    fs.mkdirSync(target);
    try{fs.symlinkSync(target,path.join(dir,'redirect'),'junction');}
    catch(e){
      if(e.code!=='EPERM')throw e;
      t.diagnostic('This sandbox disallows creating junctions. Skipping the junction fixture.');
    }
    execFileSync(exe,[],{cwd:dir,windowsHide:true,stdio:'inherit'});
    assert.deepEqual(fs.readdirSync(target),[]);
  }finally{
    assert.equal(path.dirname(fs.realpathSync(dir)),base);
    assert.equal(fs.realpathSync(dir),dir);
    assert.match(path.basename(dir),/^otp-[a-zA-Z0-9]{6}$/);
    fs.rmSync(dir,{recursive:true,maxRetries:3});
  }
});
