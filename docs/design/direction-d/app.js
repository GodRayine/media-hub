'use strict';
(function(D){
 const $=s=>document.querySelector(s);
 const redrawFocus=selector=>{D.draw();document.querySelector(selector)?.focus();};
 const planSize=()=>{const n=document.querySelectorAll('[name=episode]:checked').length;const quality=$('#plan-quality').value,perFile=quality==='720p'?.7:1.4;$('#modal').querySelectorAll('.choice-files small').forEach(s=>s.textContent=perFile.toFixed(1).replace('.',',')+' ГБ');$('#plan-size').textContent='Выбрано серий: '+n+'. '+quality+', примерно '+(n*perFile).toFixed(1).replace('.',',')+' ГБ. Свободно 186 ГБ.';$('#plan-error').hidden=n>0;};
 $('#modal').addEventListener('keydown',event=>{
  if(event.key!=='Tab')return;
  const controls=[...$('#modal').querySelectorAll('button:not(:disabled),input:not(:disabled),select:not(:disabled),a[href]')].filter(e=>e.getClientRects().length);
  const first=controls[0],last=controls.at(-1);
  if(event.shiftKey&&document.activeElement===first){event.preventDefault();last?.focus();}
  else if(!event.shiftKey&&document.activeElement===last){event.preventDefault();first?.focus();}
 });
 $('#modal').addEventListener('close',()=>{if($('#modal').skipRestore){$('#modal').skipRestore=false;return;}if(D.modalOpener?.isConnected)D.modalOpener.focus();else $('#content').focus();});
 $('#global-search').addEventListener('input',event=>{D.query=event.target.value;D.route='library';D.filter='all';location.hash='library';D.draw();});
 document.addEventListener('submit',event=>{if(event.target.id!=='source-form')return;event.preventDefault();D.sourceQuery=$('#source-query').value;D.sourceSearched=true;D.draw();$('#source-query').focus();});
 document.addEventListener('click',event=>{
  const b=event.target.closest('button');if(!b)return;
  if(b.hasAttribute('data-close'))D.closeModal();
  else if(b.dataset.route){if(b.dataset.route==='pairing')D.pairStep=1;D.query='';$('#global-search').value='';D.filter='all';D.go(b.dataset.route);}
  else if(b.dataset.dialog)D.openModal(b.dataset.dialog);
  else if(b.dataset.detail){D.detailTab='files';D.go('detail',b.dataset.detail);}
  else if(b.dataset.play)D.go('player',b.dataset.play);
  else if(b.dataset.filter){D.filter=b.dataset.filter;redrawFocus(`[data-filter="${D.filter}"]`);}
  else if(b.dataset.view){D.view=b.dataset.view;redrawFocus(`[data-view="${D.view}"]`);}
  else if(b.hasAttribute('data-reset')){D.query='';D.filter='all';$('#global-search').value='';D.go('library');}
  else if(b.dataset.detailTab){D.detailTab=b.dataset.detailTab;redrawFocus(`[data-detail-tab="${D.detailTab}"]`);}
  else if(b.dataset.options)D.openModal('options',b.dataset.options);
  else if(b.dataset.plan)D.openModal('plan',b.dataset.plan);
  else if(b.dataset.copy)D.openModal('copy',b.dataset.copy);
  else if(b.dataset.save){const m=D.item(b.dataset.save);m.saved=!m.saved;D.closeModal(true);D.draw();document.querySelector(`[data-save="${m.id}"]`)?.focus();D.notice(m.saved?'Добавлено в «Посмотреть позже»':'Убрано из «Посмотреть позже»');}
  else if(b.hasAttribute('data-confirm-plan')){
   const selected=[...document.querySelectorAll('[name=episode]:checked')];
   if(!selected.length){$('#plan-error').hidden=false;document.querySelector('[name=episode]').focus();return;}
   const quality=$('#plan-quality').value,folder=$('#plan-folder').value;
   D.jobs.push({id:Date.now(),title:D.release.title,image:'moon',kind:'series',quality,folder,files:selected.length,state:'waiting',progress:0,size:(selected.length*(quality==='720p'?.7:1.4)).toFixed(1).replace('.',',')+' ГБ',received:'0 МБ'});
   D.go('downloads');D.notice('Выбранные серии добавлены в загрузки');
  } else if(b.dataset.confirmCopy){const m=D.item(b.dataset.confirmCopy);D.jobs.push({id:Date.now(),title:m.title,image:m.image,files:1,state:'waiting',progress:0,size:m.size,received:'0 МБ'});D.go('downloads');D.notice('Передача добавлена в очередь');}
  else if(b.dataset.pause){const job=D.jobs.find(j=>j.id===Number(b.dataset.pause));if(job){job.state=job.state==='paused'?(D.jobs.some(j=>j.state==='active')?'waiting':'active'):'paused';redrawFocus(`[data-pause="${job.id}"]`);}}
  else if(b.dataset.cancel)D.openModal('cancel',b.dataset.cancel);
  else if(b.dataset.confirmCancel){D.jobs=D.jobs.filter(j=>j.id!==Number(b.dataset.confirmCancel));if(!D.jobs.some(j=>j.state==='active')){const next=D.jobs.find(j=>j.state==='waiting');if(next)next.state='active';}D.go('downloads');D.notice('Задание убрано. Файлы сохранены.');}
  else if(b.dataset.sourceTab){D.sourceTab=b.dataset.sourceTab;redrawFocus(`[data-source-tab="${D.sourceTab}"]`);}
  else if(b.hasAttribute('data-source-example')){D.sourceQuery='Лунная экспедиция';D.sourceSearched=true;D.draw();$('#source-query').focus();}
  else if(b.hasAttribute('data-network')){D.offline=!D.offline;D.draw();document.querySelector('[data-network]')?.focus();}
  else if(b.hasAttribute('data-retry')){D.offline=false;D.draw();$('#source-query')?.focus();}
  else if(b.dataset.version){D.preferred=b.dataset.version;redrawFocus(`[data-version="${D.preferred}"]`);D.notice('Версия выбрана. Обе копии сохранены.');}
  else if(b.dataset.settingsTab){D.settingsTab=b.dataset.settingsTab;redrawFocus(`[data-settings-tab="${D.settingsTab}"]`);}
  else if(b.dataset.theme){document.documentElement.dataset.theme=b.dataset.theme;redrawFocus(`[data-theme="${b.dataset.theme}"]`);}
  else if(b.hasAttribute('data-import-example')){if(!D.imported){D.media.push({id:'local-record',title:'Локальная запись',year:2026,genre:'Видео',image:'moon',duration:'6:00',position:'0:00',progress:0,size:'240 МБ',local:true,saved:false,description:'Готовый пример импорта, пользовательские файлы не открывались.'});D.imported=true;}D.go('library');D.notice('Пример файла добавлен в медиатеку');}
  else if(b.hasAttribute('data-toggle-play')){D.playing=!D.playing;redrawFocus('[data-toggle-play]');D.notice(D.playing?'Пример: воспроизведение':'Пример: пауза');}
  else if(b.hasAttribute('data-apply-tracks')){D.trackChoice={audio:$('#audio').value,subtitles:$('#subtitles').value,speed:$('#speed').value};D.closeModal();D.notice('Выбрано: '+D.trackChoice.audio+', '+D.trackChoice.speed);}
  else if(b.hasAttribute('data-apply-grants')){D.grants=[...$('#modal').querySelectorAll('input')].map(i=>i.checked);D.closeModal();D.notice('Права изменены в примере');}
  else if(b.hasAttribute('data-apply-folder')){D.storageFolder=$('#storage-folder').value;D.closeModal();D.notice('Для новых файлов выбрана папка «'+D.storageFolder+'»');}
  else if(b.hasAttribute('data-apply-reader')){const size=$('#reader-size').value;D.closeModal();$('.reader article').style.fontSize=size+'px';}
  else if(b.hasAttribute('data-pair-next')){D.pairStep=Math.min(3,D.pairStep+1);D.draw();$('#content').focus();}
  else if(b.hasAttribute('data-pair-done')){D.go('devices');D.notice('Пример подключения завершён. Новое соединение не создавалось.');}
 });
 document.addEventListener('change',event=>{
  const t=event.target;
  if(t.id==='sort'){D.order=t.value;redrawFocus('#sort');}
  else if(t.name==='episode'||t.id==='plan-quality')planSize();
  else if(t.id==='text-size'){D.textSize=t.value;document.documentElement.dataset.textSize=t.value;}
  else if(['wifi-only','parallel'].includes(t.id)){D[t.id]=t.type==='checkbox'?t.checked:t.value;D.notice('Настройка сохранена в примере');}
 });
 document.addEventListener('input',event=>{if(event.target.id==='seek')$('#play-time').textContent=event.target.value+'% / '+D.item(D.selected).duration;});
 document.addEventListener('keydown',event=>{if(event.ctrlKey&&event.key.toLowerCase()==='k'&&!$('#modal').open){event.preventDefault();$('#global-search').focus();}});
 window.addEventListener('hashchange',()=>{const route=location.hash.slice(1);if(D.routes.includes(route)&&route!==D.route){D.route=route;D.draw();}});
 const initial=location.hash.slice(1);if(D.routes.includes(initial))D.route=initial;
 D.draw();
})(window.MediaD);
