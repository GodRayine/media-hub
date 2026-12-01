'use strict';
window.MediaD={
 route:'library',selected:'spring',query:'',filter:'all',order:'recent',view:'grid',detailTab:'files',settingsTab:'appearance',sourceTab:'catalog',sourceQuery:'',sourceSearched:false,offline:false,playing:false,pairStep:1,preferred:'',imported:false,
 media:[
  {id:'spring',title:'Spring',year:2019,genre:'Фэнтези',image:'spring',duration:'7:44',position:'3:12',progress:41,size:'1,2 ГБ',local:true,saved:false,description:'Юная пастушка и её собака пробуждают древних духов, чтобы вернуть весну в замёрзшую долину.'},
  {id:'sintel',title:'Sintel',year:2010,genre:'Приключения',image:'sintel',duration:'14:48',position:'8:26',progress:57,size:'2,4 ГБ',local:true,saved:true,description:'В поисках маленького дракона Синтел отправляется в путешествие через горы и незнакомые города.'},
  {id:'steel',title:'Tears of Steel',year:2012,genre:'Фантастика',image:'steel',duration:'12:14',position:'0:00',progress:0,size:'1,8 ГБ',local:false,saved:false,description:'Команда учёных и бойцов пытается изменить прошлое и остановить противостояние людей и машин.'},
  {id:'bunny',title:'Big Buck Bunny',year:2008,genre:'Комедия',image:'bunny',duration:'9:56',position:'0:00',progress:0,size:'860 МБ',local:true,saved:false,description:'Большой добродушный кролик встречает троих лесных хулиганов.'}
 ],
 release:{id:'moon',title:'Лунная экспедиция',image:'moon',year:2026,size:'4,2 ГБ',local:false,description:'Демонстрационный сериал для сценария выбора серий.'},
 textSize:'100',parallel:'1','wifi-only':true,storageFolder:'Медиа',
 jobs:[{id:1,title:'Лунная экспедиция',image:'moon',kind:'series',files:3,state:'active',progress:38,size:'4,2 ГБ',received:'1,6 ГБ'},{id:2,title:'Tears of Steel',image:'steel',files:1,state:'waiting',progress:0,size:'1,8 ГБ',received:'0 МБ'}],
 routes:['library','films','series','saved','local','sources','downloads','documents','devices','settings','detail','player','conflict','reader','pairing','extensions'],
 labels:{library:'Медиатека',films:'Фильмы',series:'Сериалы',saved:'Посмотреть позже',local:'На устройстве',sources:'Источники',downloads:'Загрузки',documents:'Документы',devices:'Устройства',settings:'Настройки',detail:'Медиатека',player:'Просмотр',conflict:'Версии документа',reader:'Чтение',pairing:'Подключение устройства',extensions:'Расширения'},
 icon(name){return `<img class="icon" src="assets/icons/${name}.svg" alt="">`;},
 image(item){return 'assets/'+item.image+'.webp';},
 item(id){return this.media.find(m=>m.id===id)||this.release;},
 esc(value){return String(value).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));},
 button(text,attrs='',kind='secondary',icon=''){return `<button class="button ${kind}" ${attrs}>${icon?this.icon(icon):''}${text}</button>`;},
 title(text,copy='',action=''){return `<header class="page-title"><div class="title-line"><h1>${text}</h1>${action}</div>${copy?`<p>${copy}</p>`:''}</header>`;},
 notice(message){const n=document.querySelector('#notice');n.textContent=message;n.hidden=false;clearTimeout(this.timer);this.timer=setTimeout(()=>n.hidden=true,5000);},
 closeModal(next=false){const d=document.querySelector('#modal');if(d.open){d.skipRestore=next;d.close();}},
 go(route,id){if(!this.routes.includes(route))return;this.closeModal(true);this.route=route;if(id)this.selected=id;location.hash=route;this.draw();document.querySelector('#content').focus({preventScroll:true});window.scrollTo({top:0,left:0,behavior:'instant'});},
 nav(){
  const rows=[['library','layout-grid','Медиатека'],['films','movie','Фильмы'],['series','movie','Сериалы'],['documents','books','Документы'],['sources','world','Источники'],['downloads','download','Загрузки'],['devices','devices','Устройства'],['saved','circle-check','Отложенное'],['local','folder','На устройстве']];
  const active=['detail','player'].includes(this.route)?'library':['reader','conflict'].includes(this.route)?'documents':this.route==='pairing'?'devices':this.route;
  const row=([id,icon,label])=>`<button class="nav-item" data-route="${id}" ${active===id?'aria-current="page"':''}>${this.icon(icon)}${label}${id==='downloads'?`<span class="count">${this.jobs.length}</span>`:''}</button>`;
  return `<div class="nav-group">${rows.slice(0,4).map(row).join('')}</div><div class="nav-group">${rows.slice(4,7).map(row).join('')}</div><p class="nav-label">Коллекции</p><div class="nav-group">${rows.slice(7).map(row).join('')}</div>`;
 },
 draw(){
  document.querySelector('#navigation').innerHTML=this.nav();
  document.querySelector('#crumb').textContent=this.labels[this.route];
  document.querySelectorAll('.bottom-nav [data-route]').forEach(b=>{if(b.dataset.route===this.route)b.setAttribute('aria-current','page');else b.removeAttribute('aria-current');});
  document.querySelector('#content').innerHTML=this.render();
  const textSize=document.querySelector('#text-size');if(textSize)textSize.value=this.textSize;
  const parallel=document.querySelector('#parallel');if(parallel)parallel.value=this.parallel;
  const wifi=document.querySelector('#wifi-only');if(wifi)wifi.checked=this['wifi-only'];
 },
 empty(title,copy,action=''){return `<section class="empty">${this.icon('folder')}<h2>${title}</h2><p>${copy}</p>${action}</section>`;}
};
