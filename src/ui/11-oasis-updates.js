// Only the desktop host can verify a release or supply an installation candidate.
(()=>{
 'use strict';
 const V=globalThis.VW,{$,icon,esc,modal}=V.ui;
 const en=V.i18n.locale==='en',t=(zh,english)=>en?english:zh;
 // Keep the installed release readable offline and after an update check.
 // The shorter feed summary belongs only to the available update.
 const title=t('支持 VISE 0.9.0 和 1.0.1','VISE 0.9.0 and 1.0.1 support');
 const sections=[
   [t('已有车库继续使用原版本','Your existing garage stays on its version'),
    t('更新工坊会保留原有的 VISE、已安装车辆和启用状态。想试用另一个版本时，请使用独立运行目录。','Updating OASIS keeps your VISE version, installed vehicles and enabled choices. Use a separate runner folder to try a different version.')],
   [t('新建车库时核对版本','Check the version during setup'),
    t('Windows 版沿用来源目录中识别到的版本。新的独立车库在来源未安装 VISE 时默认使用 1.0.1。新车库可能需要重新预热。','On Windows, a new managed garage uses the version detected in the source folder. If VISE is absent, it defaults to 1.0.1. A new garage may need to build its own shader cache.')],
   [t('检查贴图加载','Check texture loading'),
    t('工坊按 VISE 版本查找贴图资源。遇到组件混用或贴图表未切换时，请查看配置提示和本次启动日志。','OASIS checks texture paths for your VISE version. Review the setup warnings and session log if components are mixed or the texture table did not switch.')],
   [t('兼容清单自动更新','Automatic compatibility checks'),
    t('Windows 版每 24 小时最多检查一次签名清单，验证通过的新增记录在下次启动时生效。不会自动升级 VISE。离线仍可使用已知版本。','On Windows, OASIS checks the signed list at most once every 24 hours. Verified additions apply on the next launch. VISE stays on your chosen version, and known versions still work offline.')]
 ];
 let host=false,checking=false,installing=false,repairing=false,status='',failure='',offer=null,percent=0;
 const busy=()=>checking||installing||repairing;
 let read=false,auto=true,repairNote='';
 try{read=localStorage.getItem('oasis.news.read')===V.version;auto=localStorage.getItem('oasis.news.auto')!=='off'}catch{}
 function mount(root){
   root.innerHTML=`<div class="on-version"><b>NEW</b><span></span></div>
    <div class="on-links"><button type="button" id="os-bulletin" aria-haspopup="dialog">${t('查看公告','Release notes')} ${icon('arrow-right')}</button>
    ${V.desktop.available?'<button type="button" id="os-update"></button>':
      `<button type="button" id="os-import-guide" aria-haspopup="dialog">${icon('book-open')}${t('导入教程','Import guide')}</button>`}</div>`;
   $('#os-bulletin').onclick=show;
   if($('#os-import-guide'))$('#os-import-guide').onclick=V.ui.gameImportGuide;
   if($('#os-update'))$('#os-update').onclick=()=>{
     const next=offer;
     show();
     if(next)install(next);else check(true);
   };
   refresh();
 }
 function refresh(){
   const strip=$('#os-news');
   if(strip){
     strip.querySelector('b').hidden=read&&!offer;
     strip.querySelector('.on-version span').textContent='OASIS '+(offer?.version||V.version);
     const button=$('#os-update');
     if(button){
       button.disabled=busy()||!host;
       button.innerHTML=offer?icon('download')+t('一键更新','Update now'):
         icon('refresh-cw')+ (checking?t('检查中','Checking'):t('检查更新','Check updates'));
       button.title=offer?t('下载并重启 OASIS','Download and restart OASIS'):t('检查正式版','Check for a stable release');
     }
   }
   const panel=$('#dialog[open] .os-updates');
   if(!panel)return;
   const state=panel.querySelector('[role=status]'),action=panel.querySelector('[data-news-install]');
   const label={repaired:repairNote,empty:t('暂未发布可安装的正式版。','No signed release is available yet.'),
     unavailable:t('无法获取或验证更新，请稍后重试。','Could not retrieve or verify the release. Please retry later.'),
     current:t('当前已是最新版本。','You’re up to date.'),
     available:t('安装后将自动重启 OASIS。','OASIS will restart after installation.')};
   if(state){
     state.textContent=failure||(installing?progressText():checking?t('正在检查更新…','Checking for updates…'):
       repairing?t('正在离线补齐缺失文件…','Restoring missing files offline…'):label[status]||'');
     state.classList.toggle('on-error',!!failure||status==='unavailable');
   }
   const box=panel.querySelector('.on-offer');
   box.hidden=!offer;
   if(offer){
     box.querySelector('strong').textContent='OASIS '+offer.version;
     box.querySelector('time').textContent=offer.date+'   ·   '+(offer.size/1e6).toFixed(1)+' MB';
     box.querySelector('p').textContent=en?offer.notesEn:offer.notes;
   }
   const current=panel.querySelector('.on-current');
   if(!current.dataset.initialized){
     current.open=!offer;
     current.dataset.initialized='yes';
   }
   if(!action)return;
   action.hidden=!offer;
   action.disabled=busy();
   action.innerHTML=icon('download')+t('一键更新','Update now');
   panel.querySelector('[data-news-check]').disabled=busy()||!host;
   panel.querySelector('[data-news-repair]').disabled=busy()||!host;
   panel.querySelector('input').disabled=installing||repairing;
   panel.querySelector('progress').hidden=!installing;
   $('#dialog header button').disabled=installing||repairing;
 }
 function show(){
   read=true;
   try{localStorage.setItem('oasis.news.read',V.version)}catch{}
   const log=sections.map(([heading,body])=>
     `<p><strong>${esc(heading)}</strong><br>${esc(body)}</p>`).join('');
   modal(t('更新公告','Release notes'),`<div class="os-updates" translate="no">
     ${V.ui.oasisEngineBrand()}
     <div class="on-heading"><h3>${t('更新公告','Release notes')}</h3><span>${t('当前版本','Installed')}　${V.version}</span></div>
     <div class="on-offer" hidden><div><strong></strong><time></time></div><p></p></div>
     <div class="on-log"><details class="on-current">
       <summary><span>${esc(V.version)}</span>${esc(title)}</summary>${log}
     </details></div>
     <footer>${V.desktop.available?`<progress max="100" value="0" hidden></progress>
       <div role="status" aria-live="polite"></div>
       <div class="on-actions"><label><input type="checkbox" ${auto?'checked':''}> ${t('每天自动检查','Check daily')}</label>
       <button class="button plain" data-news-repair type="button" title="${t('离线补齐缺少的 DLL、说明和许可文件，不覆盖已有文件。','Restore missing DLLs, guides and licences offline. Existing files stay unchanged.')}">${icon('plus',15)}${t('补齐缺失文件','Restore missing files')}</button>
       <button class="button light" data-news-check type="button">${icon('refresh-cw',15)}${t('检查更新','Check now')}</button>
       <button class="button primary" data-news-install type="button" hidden></button></div>`:
       `<div class="on-actions"><span>${t('离线网页版 · 一键更新仅限 Windows 版','Offline web app · One-click updates require Windows')}</span></div>`}</footer>
    </div>`);
   const d=$('#dialog'),checkBtn=d.querySelector('[data-news-check]');
   if(checkBtn){
     checkBtn.onclick=()=>check(true);
     d.querySelector('[data-news-repair]').onclick=repair;
     d.querySelector('[data-news-install]').onclick=()=>install(offer);
     d.querySelector('input').onchange=e=>{
       auto=e.target.checked;
       try{localStorage.setItem('oasis.news.auto',auto?'on':'off')}catch{}
     };
   }
   refresh();
 }
 async function check(manual){
   if(!host||busy())return;
   checking=true;failure='';refresh();
   try{
     const r=await V.desktop.call('update.check',{manual});
     status=r.state;
     offer=status==='available'?r:null;
   }catch{status='unavailable';offer=null}
   finally{checking=false;refresh()}
 }
 async function repair(){
   if(!host||busy()||V.app.editing()||!$('#os-news'))return;
   const d=$('#dialog'),prevent=e=>e.preventDefault();
   d.addEventListener('cancel',prevent);
   repairing=true;failure='';refresh();
   try{
     const {restored}=await V.desktop.call('update.repair',{});
     if(!Number.isSafeInteger(restored)||restored<0)throw Error('Invalid restore count');
     status='repaired';
     repairNote=restored?t(`已补齐 ${restored} 个文件，已有文件未改动。`,`Restored ${restored} ${restored===1?'file':'files'}. Existing files were unchanged.`):
       t('未发现缺失的程序文件。','No bundled files are missing.');
   }catch{
     failure=t('未能补齐文件，请确认程序目录可写后重试。','Could not restore files. Check permissions on the app folder and try again.');
   }finally{
     repairing=false;
     d.removeEventListener('cancel',prevent);
     refresh();
   }
 }
 function progressText(){
   if(percent===100)return t('已验证更新包，正在重启…','Update verified. Restarting…');
   return percent?t('正在下载更新','Downloading update')+'  '+percent+'%':t('正在验证版本信息…','Verifying release…');
 }
 function progress(n){
   if(!installing)return;
   percent=Math.max(0,Math.min(100,n));
   const bar=$('.os-updates progress');
   if(bar){bar.value=percent;$('.os-updates [role=status]').textContent=progressText()}
 }
 async function install(next){
   if(!host||!next||next!==offer||busy()||V.app.editing()||!$('#os-news'))return;
   const d=$('#dialog'),prevent=e=>e.preventDefault();
   d.addEventListener('cancel',prevent);
   installing=true;failure='';percent=0;refresh();progress(0);
   try{
     try{localStorage.setItem('oasis.news.pending',next.version)}catch{}
     await V.desktop.call('update.install',{version:next.version});
     progress(100);
   }catch(e){
     try{localStorage.removeItem('oasis.news.pending')}catch{}
     installing=false;failure=e.message||t('更新失败，请重试。','Update failed. Please retry.');
     d.removeEventListener('cancel',prevent);
     refresh();
   }
 }
 function start(){
   host=true;
   try{
     const pending=localStorage.getItem('oasis.news.pending');
     localStorage.removeItem('oasis.news.pending');
     if(pending===V.version)V.ui.toast(t('已更新至 OASIS ','Updated to OASIS ')+V.version);
   }catch{}
   if(auto)check(false);else refresh();
 }
 V.ui.releases={mount,progress,start};
})();
