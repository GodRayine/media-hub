'use strict';
(function(D){
  const $=s=>document.querySelector(s);
  function queue(open=true){$('#queue-panel').hidden=!open;$('#open-queue').setAttribute('aria-expanded',String(open));D.drawQueue();if(open)$('#close-queue').focus();else $('#open-queue').focus();}
  function commandResults(){const q=$('#command-input').value.trim().toLowerCase();const routes=D.commands.filter(([,name])=>name.toLowerCase().includes(q));const media=D.media.filter(m=>m.title.toLowerCase().includes(q));$('#command-results').className='command-results';$('#command-results').innerHTML=routes.map(([id,name])=>`<button class="command-result" data-route="${id}">${name}<span>Раздел</span></button>`).join('')+media.map(m=>`<button class="command-result" data-result="${m.id}">${m.title}<span>${m.local?'Локально':'Домашний ПК'}</span></button>`).join('')||'<div class="empty"><h3>Ничего не найдено</h3><p>Измените название или откройте поиск по источникам.</p><button data-route="sources">Искать в источниках</button></div>';}
  function plan(id){const m=D.item(id);D.planId=m.id;D.sheet('Выбрать загрузку',`<h3>${m.title}</h3><label for="quality">Качество</label><select id="quality"><option>1080p</option><option>720p</option></select><fieldset><legend>Серии</legend>${[1,2,3].map(n=>`<label class="check"><input name="episode" type="checkbox" value="${n}" checked>Серия ${n}</label>`).join('')}</fieldset><label for="folder">Папка</label><select id="folder"><option>Медиа на этом устройстве</option><option>Видео на этом устройстве</option></select><p class="muted" id="plan-size">3 серии / примерно 4,2 ГБ. Свободно 186 ГБ.</p><p id="plan-error" class="error" hidden>Выберите хотя бы одну серию.</p><footer><button class="primary" data-confirm-plan>Поставить в очередь</button><button data-close>Отмена</button></footer>`);}
  document.querySelectorAll('dialog').forEach(dialog=>dialog.addEventListener('close',()=>{if(dialog.suppressRestore){dialog.suppressRestore=false;return;}const t=dialog.returnTarget;if(t?.isConnected)t.focus();else $('#workspace').focus();}));
  $('#sections').addEventListener('click',()=>D.openDialog('navigation'));
  $('#open-search').addEventListener('click',()=>{D.openDialog('command-search');commandResults();});
  $('#open-settings').addEventListener('click',()=>D.openDialog('settings'));
  $('#open-queue').addEventListener('click',()=>queue($('#queue-panel').hidden));
  $('#close-queue').addEventListener('click',()=>queue(false));
  $('#toggle-network').addEventListener('click',()=>{D.offline=!D.offline;D.draw();});
  $('#command-input').addEventListener('input',commandResults);
  $('#parallel').addEventListener('change',()=>D.notify('Настройка очереди изменена в примере'));
  $('#wifi-only').addEventListener('change',()=>D.notify('Правило передачи изменено в примере'));
  $('#demo-storage').addEventListener('click',()=>$('#storage-info').hidden=!$('#storage-info').hidden);
  document.addEventListener('click',event=>{const b=event.target.closest('button');if(!b)return;
    if(b.hasAttribute('data-close'))b.closest('dialog')?.close();
    else if(b.dataset.route){if(b.dataset.route==='pairing')D.pairingStep=1;D.go(b.dataset.route);}
    else if(b.hasAttribute('data-menu'))D.openDialog('navigation');
    else if(b.hasAttribute('data-search')){D.openDialog('command-search');commandResults();}
    else if(b.hasAttribute('data-queue')){D.closeDialogs();queue();}
    else if(b.dataset.theme){document.documentElement.dataset.theme=b.dataset.theme;D.draw();}
    else if(b.dataset.filter){D.filter=b.dataset.filter;D.draw();}
    else if(b.hasAttribute('data-reset')){D.filter='all';D.query='';D.draw();}
    else if(b.dataset.result){D.filter='all';D.query='';D.openId=Number(b.dataset.result);D.go('library');$('#workspace .material[open] summary')?.focus();}
    else if(b.dataset.detailTab){const material=b.closest('.material'),m=D.item(material.dataset.id),panel=material.querySelector('.detail-content');material.querySelectorAll('[role=tab]').forEach(t=>{t.setAttribute('aria-selected',String(t===b));t.tabIndex=t===b?0:-1;});panel.innerHTML=D.detailContent(m,b.dataset.detailTab);panel.setAttribute('aria-labelledby',b.id);}
    else if(b.dataset.plan)plan(b.dataset.plan);
    else if(b.hasAttribute('data-confirm-plan')){const selected=[...document.querySelectorAll('[name=episode]:checked')];if(!selected.length){$('#plan-error').hidden=false;document.querySelector('[name=episode]').focus();return;}D.jobs.push({id:Date.now(),title:D.item(D.planId).title,count:selected.length});D.closeDialogs();queue();D.notify('Пример задания добавлен в очередь');}
    else if(b.hasAttribute('data-pause')){D.paused=!D.paused;D.drawQueue();document.querySelector('[data-pause]').focus();}
    else if(b.dataset.cancelJob){D.jobs=D.jobs.filter(j=>j.id!==Number(b.dataset.cancelJob));D.drawQueue();D.notify('Задание убрано, файлы не удалены');}
    else if(b.dataset.play){D.playId=Number(b.dataset.play);D.go('player');}
    else if(b.dataset.copy){const m=D.item(b.dataset.copy);D.sheet('Скопировать к себе',`<h3>${m.title}</h3><p>${D.offline?'Домашний ПК сейчас недоступен. Можно вернуться в каталог и повторить при подключении.':`Источник: Домашний ПК. Для выбранных файлов потребуется ${m.size}.`}</p><button ${D.offline?'disabled':''} class="primary" data-demo-copy>Добавить передачу</button>`);}
    else if(b.hasAttribute('data-demo-copy')){D.closeDialogs();D.notify('Пример передачи добавлен. Реальные файлы не копируются.');}
    else if(b.dataset.version){D.preferred=b.dataset.version;D.draw();D.notify('Версия выбрана. Вторая копия сохранена.');}
    else if(b.hasAttribute('data-pair-next')){D.pairingStep=Math.min(3,D.pairingStep+1);D.draw();$('#workspace').focus();}
    else if(b.hasAttribute('data-pair-done')){D.go('devices');D.notify('Сценарий подключения завершён в примере');}
    else if(b.hasAttribute('data-grants'))D.sheet('Доступ домашнего ПК','<label class="check"><input type="checkbox" checked>Просмотр библиотеки</label><label class="check"><input type="checkbox" checked>Копирование файлов</label><label class="check"><input type="checkbox">Управление загрузками</label><button class="primary" data-save-grants>Сохранить выбор</button>');
    else if(b.hasAttribute('data-save-grants')){D.closeDialogs();D.notify('Разрешения изменены только в примере');}
    else if(b.hasAttribute('data-retry')){D.offline=false;D.draw();}
    else if(b.id==='import-demo')D.sheet('Добавить файлы','<p>Импорт добавляет файлы без перемещения и переименования. В этом макете можно добавить только пример.</p><button class="primary" data-import-example>Добавить пример</button>');
    else if(b.hasAttribute('data-import-example')){D.closeDialogs();D.notify('Пример импорта добавлен, пользовательские папки не открывались');}
    else if(b.hasAttribute('data-module'))D.sheet('Права источника','<h3>AniLiberty</h3><p>Сетевой доступ ограничен доменами источника. Изменения прав требуют подтверждения перед обновлением.</p><button data-close>Понятно</button>');
    else if(b.hasAttribute('data-toggle-play')){D.playing=!D.playing;b.textContent=D.playing?'Пауза':'Продолжить';}
    else if(b.hasAttribute('data-tracks'))D.sheet('Дорожки','<label for="audio">Звуковая дорожка</label><select id="audio"><option>Русская</option><option>Оригинальная</option></select><label for="subtitles">Субтитры</label><select id="subtitles"><option>Выключены</option><option>Русские</option></select><button data-close>Применить в примере</button>');
  });
  document.addEventListener('change',event=>{if(event.target.id==='sort-order'){D.order=event.target.value;D.draw();}if(event.target.name==='episode'){const n=document.querySelectorAll('[name=episode]:checked').length;$('#plan-size').textContent=`Выбрано серий: ${n}. Примерный объём ${(n*1.4).toFixed(1)} ГБ.`;$('#plan-error').hidden=n>0;}});
  document.addEventListener('input',event=>{if(event.target.id==='seek'){const n=Number(event.target.value);$('#play-time').textContent=Math.floor(n/60)+':'+String(n%60).padStart(2,'0')+' / 24:18';}});
  document.addEventListener('toggle',event=>{if(event.target.matches?.('.material')&&event.target.open){D.openId=Number(event.target.dataset.id);document.querySelectorAll('.material[open]').forEach(d=>{if(d!==event.target)d.open=false;});}},true);
  document.addEventListener('keydown',event=>{if(event.ctrlKey&&event.key.toLowerCase()==='k'){event.preventDefault();D.openDialog('command-search');commandResults();}if(event.key==='Escape'&&!document.querySelector('dialog[open]')&&!$('#queue-panel').hidden)queue(false);
    const tab=event.target.closest?.('[role=tab]');if(tab&&['ArrowLeft','ArrowRight','Home','End'].includes(event.key)){event.preventDefault();const tabs=[...tab.parentElement.querySelectorAll('[role=tab]')],i=tabs.indexOf(tab),next=event.key==='Home'?0:event.key==='End'?tabs.length-1:(i+(event.key==='ArrowRight'?1:-1)+tabs.length)%tabs.length;tabs[next].focus();tabs[next].click();}});
  window.addEventListener('hashchange',()=>{const r=location.hash.slice(1);if(D.routes.includes(r)&&r!==D.route){D.route=r;D.draw();}});
  const initial=location.hash.slice(1);if(D.commands.some(([id])=>id===initial))D.route=initial;
  D.draw();D.drawQueue();
})(window.CatalogDemo);
