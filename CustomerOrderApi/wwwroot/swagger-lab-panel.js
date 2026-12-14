/* Панель демонстрационных запросов. Токен совместим со страницей чата. */
(() => {
'use strict';
const LABS = [
  {
    id: 'lr2', name: 'ЛР №2 (ProductApi)',
    endpoints: [
      { method: 'GET', path: '/about', title: 'Пользовательский маршрут /about (ЛР №2)',
        desc: 'Проверяет маршрут /about и прохождение запроса через middleware-логирование.',
        expect: 'Ожидается: 200 OK — Product API — лабораторная работа №2.' },
      { method: 'GET', path: '/api/Products?page=1&pageSize=2', title: 'Получить товары с пагинацией',
        desc: 'Загружает список товаров с параметрами page=1 и pageSize=2 (Skip/Take).',
        expect: 'Ожидается: 200 OK + первые 2 товара (Laptop, Mouse).' },
      { method: 'GET', path: '/api/Products/1', title: 'Получить товар по ID',
        desc: 'Ищет товар с id=1 и возвращает объект Product в формате JSON.',
        expect: 'Ожидается: 200 OK — Laptop (Electronics).' },
      { method: 'GET', path: '/api/Products/category/Electronics', title: 'Фильтр товаров по категории',
        desc: 'Фильтрует товары по категории Electronics без учёта регистра.',
        expect: 'Ожидается: 200 OK + товары категории Electronics.' },
      { method: 'POST', path: '/api/Products', title: 'Создать новый товар (с валидацией)',
        desc: 'Создаёт товар и возвращает 201 Created (при неверных данных — 400 Bad Request).',
        expect: 'Ожидается: 201 Created + созданный товар.',
        body: { name: 'Test Product', price: 999.99, category: 'Electronics' } },
      { method: 'PUT', path: '/api/Products/1', title: 'Обновить товар с ID=1',
        desc: 'Обновляет название, цену и категорию товара с проверкой валидации.',
        expect: 'Ожидается: 204 No Content.',
        body: { name: 'Updated Laptop', price: 1199.5, category: 'Electronics' } },
      { method: 'DELETE', path: '/api/Products/999', title: 'Удалить товар по ID (проверка 404 для 999)',
        desc: 'Удаляет товар из списка (для id=999 возвращает 404, для существующего — 204 No Content).',
        expect: 'Ожидается: 404 Not Found (или 204 для существующего ID).' }
    ]
  },
  { id: 'lr3', name: 'ЛР №3 (Middleware)', endpoints: [] },
  { id: 'lr4', name: 'ЛР №4 (EF Core CRUD)', endpoints: [] },
  { id: 'lr5', name: 'ЛР №5 (Identity + JWT)', endpoints: [] },
  { id: 'lr67', name: 'ЛР №6–7 (Валюты + Фон)', endpoints: [] },
  { id: 'lr8', name: 'ЛР №8 (SignalR Чат)', endpoints: [],
    ui: { title: 'UI /chat.html', href: '/chat.html',
          text: 'Открыта страница SignalR-чата (/chat.html) в новой вкладке.\nОткройте 2 окна (обычное и инкогнито) для проверки:\n1. Общий чат\n2. Чат с админом\n3. Комнаты (General / Support / Sales)\n4. Приватные сообщения' } },
  { id: 'lr9', name: 'ЛР №9 (Безопасность)', endpoints: [] },
  { id: 'lr10', name: 'ЛР №10 (Docker)', endpoints: [] }
];const endpoint = (method, path, title, desc, expect, body) => ({method, path, title, desc, expect: 'Ожидается: ' + expect, body});
LABS[1].endpoints = [
 endpoint('GET','/status','Состояние приложения','Проверка маршрутизации и заголовка X-Processing-Time-Ms.','200 OK.'),
 endpoint('GET','/api/customers/1','Клиент по ID','Запрос проходит через middleware и контроллер.','200 OK при наличии клиента.'),
 endpoint('GET','/api/customers/0','Ограничение маршрута','ID должен быть положительным.','404 Not Found.'),
 endpoint('GET','/api/diagnostics/throw','Обработка исключений','Проверка глобального обработчика ошибок.','500 и безопасное описание ошибки.')
];
LABS[2].endpoints = [
 endpoint('GET','/api/customers','Список клиентов','Данные загружаются из SQL Server.','200 OK и список клиентов.'),
 endpoint('GET','/api/orders/customer/1','Заказы клиента','Выборка заказов по ID клиента.','200 OK.'),
 endpoint('POST','/api/customers','Создать клиента','Добавление клиента в базу данных.','201 Created.', {name:'Тест Клиент',email:'test-panel@example.com',phone:'+375291234567'}),
 endpoint('POST','/api/orders','Создать заказ','Добавление заказа существующего клиента.','201 Created.', {customerId:1,product:'Тестовый товар',amount:100}),
 endpoint('PUT','/api/customers/1','Обновить клиента','Изменение данных клиента с ID 1.','200 OK.', {id:1,name:'Иван Иванов',email:'ivan@example.com',phone:'+375291234567'}),
 endpoint('DELETE','/api/orders/999999','Удалить заказ','Безопасная проверка несуществующего ID.','404 Not Found.')
];
LABS[3].endpoints = [
 endpoint('POST','/api/auth/login','Вход администратора','При успешном входе токен сохраняется для панели и чата.','200 OK и JWT.', {email:'admin@example.com',password:'Admin123!'}),
 endpoint('GET','/api/secure/profile','Профиль пользователя','Запрос с сохранённым Bearer-токеном.','200 OK с токеном, иначе 401.'),
 endpoint('GET','/api/secure/adminonly','Роль администратора','Доступ только для Admin.','200 OK для администратора.'),
 endpoint('GET','/api/auth/users','Список пользователей','Доступ только для Admin.','200 OK для администратора.')
];
LABS[4].endpoints = [
 endpoint('GET','/api/currency/USD','Курсы валют','Запрос к внешнему сервису.','200 OK при доступности сервиса.'),
 endpoint('GET','/api/currency/US','Проверка кода валюты','Код должен состоять из трёх букв.','400 Bad Request.'),
 endpoint('GET','/api/cachedcurrency','Кэш курсов','Результат фонового обновления.','200 OK после загрузки или 404 до неё.')
];
LABS[5].endpoints = [
 endpoint('GET','/api/chat/history?take=20','История общего чата','Для запроса требуется JWT.','200 OK с токеном.'),
 endpoint('GET','/api/chat/group/General','История комнаты General','Сообщения выбранной комнаты.','200 OK с токеном.'),
 endpoint('GET','/api/chat/private/admin%40example.com','Личные сообщения','История переписки с администратором.','200 OK с токеном.')
];
LABS[6].endpoints = [
 endpoint('GET','/api/customers/search?name=Иван','Безопасный поиск','Параметризованный поиск клиента.','200 OK.'),
 endpoint('GET','/api/diagnostics/throw','Безопасная обработка ошибок','Ответ не раскрывает стек вызовов.','500 с безопасным сообщением.'),
 endpoint('GET','/api/secure/profile','Защищённый маршрут','Проверка авторизации.','401 без токена или 200 с токеном.')
];
LABS[7].endpoints = [
 endpoint('GET','/health','Проверка здоровья','Проверка доступности приложения и базы данных.','Healthy при доступности базы.'),
 endpoint('GET','/status','Статус приложения','Работает и в Docker, и при локальном запуске.','200 OK.'),
 endpoint('GET','/status/config','Конфигурация','Проверка конфигурации контейнера.','200 OK.'),
 endpoint('GET','/api/customers','Данные клиентов','Проверка сохранённых данных SQL Server.','200 OK.')
];
const TOKEN_KEY = 'customerOrderApi.jwt';
let active = 0;
let root, tabs, ops, label, status, response, badge;
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
function token() { try { return localStorage.getItem(TOKEN_KEY) || ''; } catch { return ''; } }
function updateBadge() {
 const value = token(); let email = '';
 if (value) try {
   const payload = value.split('.')[1].replace(/-/g,'+').replace(/_/g,'/');
   const claims = JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(payload), c => c.charCodeAt(0))));
   email = claims.email || claims.unique_name || claims['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress'] || '';
 } catch { /* токен может иметь неверный формат */ }
 badge.textContent = value ? `JWT активен${email ? ': ' + email : ''}` : 'JWT не задан';
 badge.classList.toggle('off', !value);
}
function showResponse(title, code, text, isError = false) {
 label.textContent = title; status.textContent = code; status.className = 'status' + (isError ? ' err' : code === '—' ? ' none' : ''); response.textContent = text;
}
async function send(item, button, product) {
 button.disabled = true;
 const headers = {}; const jwt = token();
 if (jwt && !product) headers.Authorization = 'Bearer ' + jwt;
 if (item.body) headers['Content-Type'] = 'application/json';
 showResponse(item.method + ' ' + item.path, '—', 'Выполняется запрос…');
 try {
  const result = await fetch((product ? 'http://localhost:5010' : '') + item.path, { method:item.method, headers, body:item.body ? JSON.stringify(item.body) : undefined });
  const text = await result.text(); let formatted = text;
  try { formatted = JSON.stringify(JSON.parse(text), null, 2); } catch { /* обычный текст */ }
  if (item.path === '/api/auth/login' && result.ok) {
   const data = JSON.parse(text);
   if (data.token) { localStorage.setItem(TOKEN_KEY, data.token); updateBadge(); }
  }
  const timing = result.headers.get('X-Processing-Time-Ms');
  showResponse(item.method + ' ' + item.path, result.status + ' ' + result.statusText, (timing ? 'X-Processing-Time-Ms: ' + timing + '\n\n' : '') + (formatted || '(пустой ответ)'), !result.ok);
 } catch (error) {
  showResponse(item.method + ' ' + item.path, 'Ошибка', 'Запрос не выполнен: ' + error.message + (product ? '\nЗапустите ProductApi на http://localhost:5010 и откройте эту страницу через http://localhost:5020.' : ''), true);
 } finally { button.disabled = false; }
}
function setField(element, value) {
 const proto = element.tagName === 'SELECT' ? HTMLSelectElement.prototype : element.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
 Object.getOwnPropertyDescriptor(proto, 'value').set.call(element, value);
 element.dispatchEvent(new Event('input', {bubbles:true})); element.dispatchEvent(new Event('change', {bubbles:true}));
}
async function waitFor(fn, timeout = 10000) {
 const end = Date.now() + timeout; do { const result = fn(); if (result) return result; await sleep(100); } while (Date.now() < end);
 throw new Error('Не удалось найти операцию Swagger. Проверьте, что нужный API запущен.');
}
async function toSwagger(item, product) {
 try {
  const desired = product ? 'http://localhost:5010/swagger/v1/swagger.json' : '/swagger/v1/swagger.json';
  const select = await waitFor(() => document.querySelector('.swagger-ui .topbar select'));
  if (select.value !== desired) { setField(select, desired); }
  const ui = await waitFor(() => window.ui && window.ui.specSelectors && window.ui);
  await waitFor(() => ui.specSelectors.url() === desired && ui.specSelectors.loadingStatus() === 'success');
  if (!product && token() && ui.preauthorizeApiKey) ui.preauthorizeApiKey('Bearer', 'Bearer ' + token());
  const target = new URL(item.path, location.origin);
  const paths = ui.specSelectors.specJson().get('paths');
  const path = paths && paths.keySeq().toArray().find(pattern => {
   const expression = '^' + pattern.split(/(\{[^}]+\})/).map(part => part.startsWith('{') ? '[^/]+' : part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('') + '$';
   return new RegExp(expression, 'i').test(target.pathname) && paths.getIn([pattern, item.method.toLowerCase()]);
  });
  if (!path) throw new Error('Этот маршрут отсутствует в описании Swagger.');
  const block = await waitFor(() => Array.from(document.querySelectorAll('.swagger-ui .opblock')).find(el => {
   const pathNode = el.querySelector('[data-path]'); return el.classList.contains('opblock-' + item.method.toLowerCase()) && pathNode && pathNode.getAttribute('data-path') === path;
  }));
  if (!block.classList.contains('is-open')) block.querySelector('.opblock-summary-control').click();
  const tryButton = await waitFor(() => block.querySelector('button.try-out__btn'));
  if (/try it out/i.test(tryButton.textContent)) tryButton.click();
  await sleep(200);
  const patternParts = path.split('/'), actualParts = target.pathname.split('/');
  const params = Object.fromEntries(target.searchParams.entries());
  patternParts.forEach((part, i) => { if (part.startsWith('{')) params[part.slice(1,-1)] = decodeURIComponent(actualParts[i]); });
  for (const [name, value] of Object.entries(params)) {
   const row = Array.from(block.querySelectorAll('tr[data-param-name]')).find(el => el.getAttribute('data-param-name').toLowerCase() === name.toLowerCase());
   const input = row && row.querySelector('input,select,textarea'); if (input) setField(input, value);
  }
  if (item.body) {
   const textarea = await waitFor(() => block.querySelector('textarea.body-param__text'));
   setField(textarea, JSON.stringify(item.body, null, 2));
  }
  block.scrollIntoView({behavior:'smooth', block:'start'});
 } catch (error) { showResponse('В Swagger', 'Ошибка', error.message, true); }
}
function render() {
 tabs.replaceChildren(); ops.replaceChildren();
 LABS.forEach((lab, index) => {
  const b = document.createElement('button'); b.className = 'tab' + (index === active ? ' active' : ''); b.textContent = lab.name;
  b.setAttribute('aria-pressed', String(index === active)); b.onclick = () => { active = index; render(); }; tabs.append(b);
 });
 const lab = LABS[active];
 lab.endpoints.forEach(item => {
  const card = document.createElement('article'); card.className = 'op';
  const details = document.createElement('div'); const head = document.createElement('div'); head.className = 'op-head';
  const method = document.createElement('span'); method.className = 'method m-' + item.method; method.textContent = item.method;
  const path = document.createElement('span'); path.className = 'path'; path.textContent = item.path; head.append(method,path); details.append(head);
  for (const [className,text] of [['op-title',item.title],['op-desc',item.desc],['op-exp',item.expect]]) { const el = document.createElement('div'); el.className = className; el.textContent = text; details.append(el); }
  const actions = document.createElement('div'); actions.className = 'op-actions';
  const sendButton = document.createElement('button'); sendButton.className = 'btn-send'; sendButton.textContent = '▶ Отправить'; sendButton.onclick = () => send(item, sendButton, lab.id === 'lr2');
  const swaggerButton = document.createElement('button'); swaggerButton.className = 'btn-swag'; swaggerButton.textContent = '✓ В Swagger'; swaggerButton.onclick = () => toSwagger(item, lab.id === 'lr2');
  actions.append(sendButton, swaggerButton); card.append(details,actions); ops.append(card);
 });
 if (lab.ui) {
  showResponse(lab.ui.title, '—', lab.ui.text + '\n\nОткрыть чат: ' + location.origin + lab.ui.href);
  const link = document.createElement('a'); link.href = lab.ui.href; link.target = '_blank'; link.rel = 'noopener'; link.textContent = 'Открыть /chat.html ↗'; response.append('\n\n',link);
 } else showResponse('Ответ', '—', 'Нажмите «Отправить», чтобы увидеть ответ сервера.');
}
function init() {
 root = document.createElement('section'); root.id = 'lab-panel'; root.setAttribute('aria-label', 'Панель лабораторных работ');
 root.innerHTML = `<div class="header"><div><h1>Панель быстрой сдачи ЛР №2–10 — CustomerOrderApi</h1><div class="sub">Выберите вкладку нужной лабораторной → «Отправить» отправит реальный запрос. «В Swagger» подставляет тестовые данные в поля ниже</div></div><div class="actions"><span class="badge-jwt off"></span><button class="btn-head copy">Копировать Bearer</button><button class="btn-head collapse" aria-expanded="true">Свернуть</button></div></div><div class="panel-body"><nav class="tabs" aria-label="Лабораторные работы"></nav><div class="layout"><div class="ops"></div><aside class="side"><div class="resp"><div class="resp-head"><span class="resp-label">Ответ</span><span class="status none">—</span></div><pre class="resp-body" aria-live="polite"></pre></div></aside></div></div>`;
 document.querySelector('#swagger-ui').before(root);
 tabs = root.querySelector('.tabs'); ops = root.querySelector('.ops'); label = root.querySelector('.resp-label'); status = root.querySelector('.status'); response = root.querySelector('.resp-body'); badge = root.querySelector('.badge-jwt');
 root.querySelector('.collapse').onclick = event => { const body = root.querySelector('.panel-body'); body.hidden = !body.hidden; event.currentTarget.textContent = body.hidden ? 'Развернуть' : 'Свернуть'; event.currentTarget.setAttribute('aria-expanded', String(!body.hidden)); };
 root.querySelector('.copy').onclick = async () => { if (!token()) return showResponse('JWT', '—', 'Токен не задан. Выполните вход на вкладке ЛР №5.'); try { await navigator.clipboard.writeText('Bearer ' + token()); showResponse('JWT', 'OK', 'Bearer-токен скопирован.'); } catch { showResponse('JWT', 'Ошибка', 'Не удалось скопировать токен: требуется доступ к буферу обмена в защищённом контексте.', true); } };
 window.addEventListener('storage', updateBadge); window.addEventListener('focus', updateBadge); updateBadge(); render();
}
if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
