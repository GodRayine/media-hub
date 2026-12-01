'use strict';
(function(D){
 D.openModal=function(name,id){
  const dialog=document.querySelector('#modal');if(dialog.open)this.closeModal(true);
  this.modalName=name;this.modalItem=id||this.selected;this.modalOpener=document.activeElement;
  const m=this.item(this.modalItem),button=this.button.bind(this);
  let title='',body='',footer='',focus='';
  if(name==='plan'){
   this.planId=id||'moon';title='Выбрать загрузку';
   body=`<div class="modal-summary"><img src="${this.image(m)}" alt=""><div><h3>${m.title}</h3><p>Сохранить на этом устройстве</p></div></div><label class="field"><span>Качество</span><select class="input" id="plan-quality"><option>1080p</option><option>720p</option></select></label><fieldset class="choice-files"><legend>Серии</legend>${[1,2,3].map(n=>`<label class="check-label"><input type="checkbox" name="episode" value="${n}" checked><span>Серия ${n}</span><small>1,4 ГБ</small></label>`).join('')}</fieldset><label class="field"><span>Папка</span><select class="input" id="plan-folder"><option>Медиа / Сериалы</option><option>Видео / Сериалы</option></select></label><p class="muted" id="plan-size">Выбрано 3 серии. Примерно 4,2 ГБ. Свободно 186 ГБ.</p><p class="error" id="plan-error" role="alert" hidden>Выберите хотя бы одну серию.</p>`;
   footer=button('Отмена','data-close','quiet')+button('Добавить в загрузки','data-confirm-plan','primary','download');focus='#plan-quality';
  } else if(name==='import'){
   title='Добавить в медиатеку';body=`<div class="import-target">${this.icon('folder')}<h3>Файлы останутся на своих местах</h3><p>Импорт добавляет запись в библиотеку без перемещения и переименования.</p>${button(this.imported?'Пример уже добавлен':'Добавить пример файла','data-import-example '+(this.imported?'disabled':''),'secondary','plus')}</div><p class="muted">В прототипе используется готовый пример. Доступ к вашим папкам не запрашивается.</p>`;footer=button('Готово','data-close','primary');
  } else if(name==='options'){
   title=m.title;body=`<div class="modal-actions">${button('Открыть сведения',`data-detail="${m.id}"`,'quiet','movie')}${button(m.saved?'Убрать из отложенного':'Посмотреть позже',`data-save="${m.id}"`,'quiet','plus')}${!m.local?button('Скопировать к себе',`data-copy="${m.id}"`,'quiet','download'):''}</div>`;
  } else if(name==='copy'){
   title='Скопировать к себе';body=`<div class="modal-summary"><img src="${this.image(m)}" alt=""><div><h3>${m.title}</h3><p>${m.size} / Домашний ПК</p></div></div><p class="muted">${this.offline?'Домашний ПК сейчас недоступен. Передача будет ждать подключения.':'Копия появится в медиатеке, когда передача завершится.'}</p><label class="field"><span>Папка назначения</span><select class="input"><option>Медиа / Фильмы</option><option>Видео</option></select></label>`;footer=button('Отмена','data-close','quiet')+button('Добавить передачу',`data-confirm-copy="${m.id}"`,'primary','download');
  } else if(name==='cancel'){
   const job=this.jobs.find(j=>j.id===Number(id));title='Убрать задание?';body=`<h3>${job?.title||'Загрузка'}</h3><p class="muted">Уже полученные файлы останутся на устройстве. Изменится только очередь этого примера.</p>`;footer=button('Оставить','data-close','quiet')+button('Убрать из очереди',`data-confirm-cancel="${id}"`,'secondary');
  } else if(name==='tracks'){
   title='Дорожки и воспроизведение';body=`<label class="field"><span>Звук</span><select class="input" id="audio"><option>Оригинальная / стерео</option><option>Русская / пример</option></select></label><label class="field"><span>Субтитры</span><select class="input" id="subtitles"><option>Выключены</option><option>Русские / пример</option><option>English / example</option></select></label><label class="field"><span>Скорость</span><select class="input" id="speed"><option>1×</option><option>1,25×</option><option>1,5×</option><option>2×</option></select></label>`;footer=button('Применить','data-apply-tracks','primary');focus='#audio';
  } else if(name==='grants'){
   title='Доступ домашнего ПК';body=`<label class="check-label"><input type="checkbox" checked>Просмотр медиатеки</label><label class="check-label"><input type="checkbox" checked>Копирование файлов</label><label class="check-label"><input type="checkbox">Управление загрузками</label><p class="muted">Меняется только состояние примера. Настройки безопасности компьютера не затрагиваются.</p>`;footer=button('Сохранить','data-apply-grants','primary');
  } else if(name==='permissions'){
   title='Права AniLiberty';body='<h3>Поиск и получение релизов</h3><p class="muted">Сетевые запросы к доменам источника. Нет доступа к другим папкам и секретам устройств.</p><p class="muted">Перед обновлением с новыми правами приложение покажет изменения и запросит подтверждение.</p>';footer=button('Понятно','data-close','primary');
  } else if(name==='folder'){
   title='Папка для новых файлов';body='<label class="field"><span>Доступные папки в примере</span><select class="input" id="storage-folder"><option>Медиа</option><option>Видео</option></select></label><p class="muted">Существующие файлы остаются на своих местах.</p>';footer=button('Отмена','data-close','quiet')+button('Выбрать папку','data-apply-folder','primary');
  } else if(name==='reader'){
   title='Параметры чтения';body='<label class="field"><span>Размер текста</span><select class="input" id="reader-size"><option value="18">Обычный</option><option value="24">Крупный</option><option value="32">Очень крупный</option></select></label>';footer=button('Применить','data-apply-reader','primary');
  } else if(name==='navigation'){
   title='Разделы';body=`<nav class="navigation-modal" aria-label="Меню приложения">${this.nav()}<button class="nav-item" data-route="settings">${this.icon('settings')}Настройки</button></nav>`;
  } else return;
  document.querySelector('#modal-content').innerHTML=`<header class="modal-header"><h2 id="modal-title">${title}</h2><button class="icon-button" data-close aria-label="Закрыть">${this.icon('x')}</button></header><div class="modal-body">${body}</div>${footer?`<footer class="modal-footer">${footer}</footer>`:''}`;
  if(name==='tracks'&&this.trackChoice){dialog.querySelector('#audio').value=this.trackChoice.audio;dialog.querySelector('#subtitles').value=this.trackChoice.subtitles;dialog.querySelector('#speed').value=this.trackChoice.speed;}
  if(name==='grants'&&this.grants)dialog.querySelectorAll('input').forEach((c,i)=>c.checked=this.grants[i]);
  if(name==='folder')dialog.querySelector('#storage-folder').value=this.storageFolder;
  dialog.showModal();if(focus)dialog.querySelector(focus)?.focus();
 };
})(window.MediaD);
