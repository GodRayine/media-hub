'use strict';
window.CatalogDemo = {
  route: 'library', filter: 'all', order: 'added', query: '', openId: 1, planId: 1,
  offline: false, paused: false, playing: false, pairingStep: 1, preferred: '',
  jobs: [], commands: [['library','Каталог'],['sources','Источники'],['documents','Документы'],['devices','Устройства'],['extensions','Расширения']],
  routes: ['library','sources','documents','devices','extensions','conflict','reader','pairing','player'],
  media: [
    {id:1,title:'Лунная экспедиция',kind:'Сериал',year:'2026',episodes:'6 из 6 серий',availability:'На устройстве',size:'9,4 ГБ',progress:'Серия 2, остановились на 12:36',local:true},
    {id:2,title:'Город над рекой',kind:'Фильм',year:'2025',episodes:'1 файл',availability:'Домашний ПК',size:'3,8 ГБ',progress:'Ещё не смотрели',local:false},
    {id:3,title:'Северный маршрут',kind:'Сериал',year:'2024',episodes:'8 из 8 серий',availability:'На устройстве',size:'12,6 ГБ',progress:'Ещё не смотрели',local:true},
    {id:4,title:'Станция 07',kind:'Сериал',year:'2026',episodes:'2 из 10 серий',availability:'На устройстве',size:'3,1 ГБ',progress:'Остальные серии загружаются',local:true},
    {id:5,title:'Тёплый фронт',kind:'Фильм',year:'2023',episodes:'1 файл',availability:'На устройстве',size:'2,8 ГБ',progress:'Просмотрено',local:true}
  ],
  escape(value) { return String(value).replace(/[&<>"']/g, c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c])); },
  item(id) { return this.media.find(m=>m.id===Number(id)) || this.media[0]; },
  heading(title,copy,action='') { return `<header class="page-heading"><div><h1>${title}</h1><p>${copy}</p></div>${action}</header>`; },
  closeDialogs() { document.querySelectorAll('dialog[open]').forEach(d=>{d.suppressRestore=true;d.close();}); },
  notify(message) {
    const status=document.querySelector('#status');status.textContent=message;status.hidden=false;
    clearTimeout(this.toastTimer);this.toastTimer=setTimeout(()=>status.hidden=true,4500);
  },
  go(route) { if(!this.routes.includes(route))return;this.closeDialogs();this.route=route;location.hash=route;this.draw();document.querySelector('#workspace').focus(); },
  openDialog(id) {
    this.closeDialogs(); const dialog=document.getElementById(id);
    dialog.returnTarget=document.activeElement;dialog.showModal();
    if(id==='command-search') document.getElementById('command-input').focus();
  },
  sheet(title,content) {
    document.querySelector('#action-content').innerHTML=`<header class="dialog-heading"><h2 id="action-heading">${title}</h2><button data-close class="quiet">Закрыть</button></header><div class="sheet-stack">${content}</div>`;
    this.openDialog('action-sheet');
  }
};
