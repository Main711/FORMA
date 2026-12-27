const state = { csrf: '', user: null, categories: [], products: [], cart: [], orders: [], users: [], notifications: [], messages: [], waitlist: [] };
const imageBase = 'https://images.unsplash.com/';
let currentView = 'catalog';
let activeCategory = 'Все';
let currentProductId = null;
let currentRoom = 'general';
let activeAdminTab = 'orders';
let authMode = 'login';
let compareIds = JSON.parse(localStorage.getItem('forma_compare') || '[]');
let brandCompareCategory = '';
let brandCompareSelection = [];
let chatTimer = null;

const $ = (selector, root = document) => root.querySelector(selector);
const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];
const rub = value => `${new Intl.NumberFormat('ru-RU').format(value)} ₽`;
const escapeHtml = value => String(value ?? '').replace(/[&<>"']/g, char => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[char]);
const imgUrl = (id, width = 780) => /^https?:\/\//i.test(id) ? id : /^\/images\/catalog\/p\d+\.svg$/.test(id) ? id : `${imageBase}${encodeURIComponent(id)}?auto=format&fit=crop&w=${width}&q=82`;
const ratingText = product => product.reviewCount > 0 ? `★ ${Number(product.rating).toFixed(1)} (${product.reviewCount})` : 'Нет оценок';
const savedIds = () => state.user?.savedProductIds ?? [];
const productById = id => state.products.find(product => product.id === id);
const comparisonCategory = product => product?.productType?.trim().toLocaleLowerCase('ru') || product?.category?.trim().toLocaleLowerCase('ru') + ':' + product?.id;
const productMatches = (product, query) => !query || [product.name, product.brand, product.category, product.color, product.description, ...Object.entries(product.specs ?? {}).flat()].some(value => String(value ?? '').toLocaleLowerCase('ru').includes(query));
const roleName = role => ({ customer: 'Покупатель', moderator: 'Модератор', admin: 'Администратор' })[role] ?? 'Покупатель';
const dateLabel = value => new Date(value).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long', year: 'numeric' });
const shortDate = value => new Date(value).toLocaleDateString('ru-RU', { day: 'numeric', month: 'short' });

async function request(path, options = {}) {
  const headers = { ...(options.headers ?? {}) };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (!['GET', 'HEAD'].includes(options.method ?? 'GET')) headers['x-csrf-token'] = state.csrf;
  const response = await fetch(path, { credentials: 'same-origin', ...options, headers, body: options.body === undefined ? undefined : JSON.stringify(options.body) });
  const type = response.headers.get('content-type') ?? '';
  const result = type.includes('json') ? await response.json() : {};
  if (result.csrf) state.csrf = result.csrf;
  if (!response.ok) throw new Error(result.error ?? 'Не удалось выполнить запрос');
  return result;
}

async function refresh() {
  Object.assign(state, await request('/api/state'));
  if (currentView === 'admin' && state.user?.role !== 'admin') setView('catalog');
  renderAll();
}

function toast(message, isError = false) {
  const node = document.createElement('div');
  node.className = `toast${isError ? ' error' : ''}`;
  node.textContent = message;
  $('#toastStack').append(node);
  setTimeout(() => node.remove(), 3600);
}

function showError(error) {
  const message = error instanceof Error ? error.message : 'Что-то пошло не так';
  toast(message, true);
  if (/Войдите в аккаунт/.test(message)) openAuth('login');
}

function setView(view) {
  if (view === 'admin' && state.user?.role !== 'admin') { toast('Панель доступна администратору', true); return; }
  if (view === 'chat' && !state.user) return openAuth('login');
  currentView = view;
  $$('.view').forEach(section => section.classList.toggle('active-view', section.id === `${view}View`));
  $$('.nav-link').forEach(button => button.classList.toggle('active', button.dataset.view === view));
  renderAll();
  if (view === 'chat') { loadRoom(currentRoom); startChatPolling(); } else stopChatPolling();
  if (view === 'admin') renderAdmin();
  window.scrollTo({ top: 0, behavior: 'smooth' });
}

function renderAll() {
  renderNav();
  renderCatalog();
  renderSaved();
  renderCompare();
  renderOrders();
  renderAccount();
  renderNotifications();
  renderChatRooms();
  if (currentView === 'admin') renderAdmin();
  if ($('#cartOverlay').classList.contains('open')) renderCart();
  if (currentProductId && $('#productOverlay').classList.contains('open')) renderProductDetails(currentProductId);
}

function renderNav() {
  $('#cartCount').textContent = state.cart.reduce((sum, item) => sum + item.quantity, 0);
  $('#cartTitleCount').textContent = state.cart.length ? `(${state.cart.reduce((sum, item) => sum + item.quantity, 0)})` : '';
  $('#savedCount').textContent = savedIds().length || '';
  $('#compareCount').textContent = compareIds.length || '';
  $('.staff-nav').classList.toggle('hidden', state.user?.role !== 'admin');
  $('#notificationDot').classList.toggle('hidden', !state.notifications.some(item => !item.read));
  $('#accountButton').setAttribute('aria-label', state.user ? `Личный кабинет: ${state.user.name}` : 'Войти в личный кабинет');
  $$('.nav-link').forEach(button => button.classList.toggle('active', button.dataset.view === currentView));
}

function renderCategories() {
  const categories = ['Все', ...state.categories];
  $('#categoryTabs').innerHTML = categories.map(category => `<button class="category-tab${activeCategory === category ? ' active' : ''}" role="tab" aria-selected="${activeCategory === category}" data-category-filter="${escapeHtml(category)}">${escapeHtml(category)}</button>`).join('');
}

function renderBrands() {
  const select = $('#brandSelect');
  const selected = select.value || 'Все';
  const brands = ['Все', ...[...new Set(state.products.map(product => product.brand))].sort((a, b) => a.localeCompare(b, 'ru'))];
  select.innerHTML = brands.map(brand => `<option value="${escapeHtml(brand)}">${brand === 'Все' ? 'Все бренды' : escapeHtml(brand)}</option>`).join('');
  select.value = brands.includes(selected) ? selected : 'Все';
}

function highlightMatch(value, query) {
  const text = String(value ?? '');
  if (!query) return escapeHtml(text);
  const lower = text.toLocaleLowerCase('ru');
  let result = '', from = 0, index;
  while ((index = lower.indexOf(query, from)) !== -1) {
    result += escapeHtml(text.slice(from, index)) + '<mark class="search-highlight">' + escapeHtml(text.slice(index, index + query.length)) + '</mark>';
    from = index + query.length;
  }
  return result + escapeHtml(text.slice(from));
}

function productCard(product, query = '') {
  const discount = product.stock > 0 && product.stock < 3;
  const saved = savedIds().includes(product.id);
  const price = product.currentPrice ?? product.price;
  const matchFields = query ? [
    ['Категория', product.category], ['Цвет', product.color], ['Описание', product.description],
    ...Object.entries(product.specs ?? {})
  ].filter(([key, value]) => `${key} ${value}`.toLocaleLowerCase('ru').includes(query)) : [];
  const matches = matchFields.map(([key, value]) => `<div>${highlightMatch(key, query)}: ${highlightMatch(value, query)}</div>`).join('');
  return `<article class="product-card">
    <div class="product-visual">
      <img data-product="${product.id}" src="${imgUrl(product.image)}" alt="${escapeHtml(product.name)}" loading="lazy">
      ${discount ? '<span class="product-badge discount">−30% · МАЛО</span>' : product.stock === 0 ? '<span class="product-badge sold">НЕТ В НАЛИЧИИ</span>' : product.stock < 4 ? '<span class="product-badge">ОСТАЛОСЬ МАЛО</span>' : ''}
      <div class="visual-tools"><button class="visual-tool${saved ? ' selected' : ''}" data-save="${product.id}" aria-label="${saved ? 'Убрать из избранного' : 'В избранное'}" title="${saved ? 'Убрать из избранного' : 'В избранное'}"><svg viewBox="0 0 24 24"><path d="M20.5 8.8c0 5.2-8.5 10.1-8.5 10.1S3.5 14 3.5 8.8A4.3 4.3 0 0 1 12 6.7a4.3 4.3 0 0 1 8.5 2.1Z"></path></svg></button><button class="visual-tool${compareIds.includes(product.id) ? ' selected' : ''}" data-compare="${product.id}" aria-label="Добавить к сравнению" title="Сравнить"><svg viewBox="0 0 24 24"><path d="M5 19V9m7 10V5m7 14v-7M3 19h18"></path></svg></button></div>
    </div>
    <div class="product-info"><div class="product-kicker"><span>${highlightMatch(product.brand, query)}</span><span class="rating">${ratingText(product)}</span></div><h3 class="product-name" data-product="${product.id}">${highlightMatch(product.name, query)}</h3>${matches ? `<div class="product-matches">${matches}</div>` : ''}<div class="product-buy"><div class="price-block"><div class="product-price">${rub(price)}</div>${discount ? `<span class="old-price">${rub(product.price)}</span>` : ''}<div class="product-stock${product.stock < 3 ? ' low' : ''}">${product.stock === 0 ? 'Сообщить о поступлении' : product.stock < 3 ? `На складе ${product.stock} шт. · скидка 30%` : `В наличии · ${product.stock} шт.`}</div></div><button class="add-button" data-add="${product.id}" ${product.stock === 0 ? 'disabled' : ''}>${product.stock === 0 ? 'Нет' : 'Добавить'}</button></div></div>
  </article>`;
}

function renderFilterOptions(selector, values, placeholder) {
  const select = $(selector);
  const selected = select.value;
  const options = [...new Set(values.filter(value => value && !/^p\d+$/.test(value) && value !== 'Не указан'))].sort((a, b) => a.localeCompare(b, 'ru'));
  select.replaceChildren(new Option(placeholder, ''), ...options.map(value => new Option(value, value)));
  select.value = options.includes(selected) ? selected : '';
}

function renderCatalog() {
  if (!state.products.length) return;
  renderCategories();
  renderBrands();
  renderFilterOptions('#colorFilter', state.products.map(product => product.color), 'Все цвета');
  renderFilterOptions('#typeFilter', state.products.map(product => product.productType), 'Все виды');
  renderFilterOptions('#materialFilter', state.products.map(product => product.specs?.['Материал']), 'Все материалы');
  const query = $('#searchInput').value.trim().toLocaleLowerCase('ru');
  const brand = $('#brandSelect').value;
  const sort = $('#sortSelect').value;
  const color = $('#colorFilter').value;
  const type = $('#typeFilter').value;
  const material = $('#materialFilter').value;
  const minText = $('#priceMin').value, maxText = $('#priceMax').value;
  const min = minText === '' ? 0 : Number(minText), max = maxText === '' ? Infinity : Number(maxText);
  const invalidPrice = !Number.isFinite(min) || min < 0 || (maxText !== '' && (!Number.isFinite(max) || max < 0)) || min > max;
  $('#priceFilterError').classList.toggle('hidden', !invalidPrice);
  let items = state.products.filter(product => {
    const price = product.currentPrice ?? product.price;
    return !invalidPrice && (activeCategory === 'Все' || product.category === activeCategory) && (brand === 'Все' || product.brand === brand) && (!color || product.color === color) && (!type || product.productType === type) && (!material || product.specs?.['Материал'] === material) && (!$('#availableFilter').checked || product.stock > 0) && (!$('#discountFilter').checked || price < product.price) && price >= min && price <= max && productMatches(product, query);
  });
  if (sort === 'brandAsc') items.sort((a, b) => a.brand.localeCompare(b.brand, 'ru') || a.name.localeCompare(b.name, 'ru'));
  if (sort === 'nameAsc') items.sort((a, b) => a.name.localeCompare(b.name, 'ru'));
  if (sort === 'priceAsc') items.sort((a, b) => a.currentPrice - b.currentPrice);
  if (sort === 'priceDesc') items.sort((a, b) => b.currentPrice - a.currentPrice);
  if (sort === 'rating') items.sort((a, b) => b.rating - a.rating || b.reviewCount - a.reviewCount);
  if (sort === 'stockDesc') items.sort((a, b) => Number(b.stock > 0) - Number(a.stock > 0) || b.stock - a.stock);
  $('#catalogResult').textContent = `${items.length} ${items.length === 1 ? 'предмет' : items.length < 5 ? 'предмета' : 'предметов'}`;
  $('#productGrid').innerHTML = items.map(product => productCard(product, query)).join('');
  $('#productGrid').classList.toggle('hidden', !items.length);
  $('#emptyCatalog').classList.toggle('hidden', Boolean(items.length));
}

function renderSaved() {
  const items = state.products.filter(product => savedIds().includes(product.id));
  $('#savedSummary').textContent = `${items.length} ${items.length === 1 ? 'вещь' : 'вещей'}`;
  $('#savedGrid').innerHTML = items.map(product => productCard(product, '')).join('');
  $('#savedGrid').classList.toggle('hidden', !items.length);
  $('#emptySaved').classList.toggle('hidden', Boolean(items.length));
}

function renderCompare() {
  const validIds = compareIds.filter(id => productById(id));
  compareIds = validIds.length ? validIds.filter(id => comparisonCategory(productById(id)) === comparisonCategory(productById(validIds[0]))) : [];
  const products = compareIds.map(productById);
  localStorage.setItem('forma_compare', JSON.stringify(compareIds));
  $('#clearCompare').classList.toggle('hidden', !products.length);
  $('#compareTableWrap').innerHTML = '';
  $('#compareTableWrap').classList.toggle('hidden', !products.length);
  $('#emptyCompare').classList.toggle('hidden', Boolean(products.length));
  renderBrandCompare();
  if (!products.length) return;
  const specs = [...new Set(products.flatMap(product => Object.keys(product.specs ?? {})))];
  const cells = products.map(product => `<td><div class="compare-product"><img src="${imgUrl(product.image, 380)}" alt="${escapeHtml(product.name)}"><b>${escapeHtml(product.name)}</b><span>${rub(product.currentPrice)}</span><button class="text-button" data-compare-remove="${product.id}">Убрать из сравнения <span>×</span></button></div></td>`).join('');
  const row = (label, value) => `<tr><th>${escapeHtml(label)}</th>${products.map(product => `<td>${escapeHtml(value(product) ?? '—')}</td>`).join('')}</tr>`;
  $('#compareTableWrap').innerHTML = `<div class="compare-table-scroller"><table class="compare-table"><thead><tr><th>ХАРАКТЕРИСТИКА</th>${cells}</tr></thead><tbody>${row('Бренд', item => item.brand)}${row('Категория', item => item.category)}${row('Цвет', item => item.color)}${row('Рейтинг', item => `★ ${item.rating} · ${item.reviewCount} отзывов`)}${specs.map(spec => row(spec, item => item.specs[spec])).join('')}</tbody></table></div>`;
}

function renderBrandCompare() {
  const categories = [...new Set(state.products.map(product => product.category).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'ru'));
  if (brandCompareCategory && !categories.includes(brandCompareCategory)) { brandCompareCategory = ''; brandCompareSelection = []; }
  const categoryProducts = state.products.filter(product => product.category === brandCompareCategory);
  const brands = [...new Set(categoryProducts.map(product => product.brand).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'ru'));
  brandCompareSelection = brandCompareSelection.filter(brand => brands.includes(brand));
  $('#brandCompareCategory').innerHTML = `<option value="">Выберите категорию</option>` + categories.map(item => `<option value="${escapeHtml(item)}" ${item === brandCompareCategory ? 'selected' : ''}>${escapeHtml(item)}</option>`).join('');
  $('#brandCompareNote').textContent = 'Статистика только по товарам каталога в выбранной категории; средний рейтинг не взвешен по числу отзывов.';
  // Brand and category names come from catalog data and are escaped before HTML interpolation.
  $('#brandCompareChoices').innerHTML = brands.map((brand, index) => `<label><input type="checkbox" data-brand-index="${index}" ${brandCompareSelection.includes(brand) ? 'checked' : ''}> ${escapeHtml(brand)}</label>`).join('');
  $('#brandCompareClear').classList.toggle('hidden', !brandCompareCategory);
  $('#brandCompareEmpty').textContent = !brandCompareCategory ? 'Выберите категорию, затем отметьте бренды для сравнения.' : brands.length < 2 ? 'В этой категории недостаточно брендов для сравнения.' : brandCompareSelection.length < 2 ? 'Выберите хотя бы два бренда этой категории.' : '';
  $('#brandCompareEmpty').classList.toggle('hidden', brandCompareSelection.length >= 2);
  const brandStats = brandCompareSelection.map(brand => {
    const items = categoryProducts.filter(product => product.brand === brand);
    const prices = items.map(item => Number(item.currentPrice ?? item.price)).filter(Number.isFinite);
    const ratings = items.filter(item => item.rating != null).map(item => Number(item.rating)).filter(Number.isFinite);
    return { brand, items, price: prices.length ? rub(Math.round(prices.reduce((a, b) => a + b, 0) / prices.length)) : '—', rating: ratings.length ? (ratings.reduce((a, b) => a + b, 0) / ratings.length).toFixed(1) : '—' };
  });
  $('#brandCompareTableWrap').innerHTML = brandStats.length >= 2 ? `<div class="compare-table-scroller"><table class="compare-table brand-compare-table"><thead><tr><th>ПОКАЗАТЕЛЬ</th>${brandStats.map(stat => `<th>${escapeHtml(stat.brand)}</th>`).join('')}</tr></thead><tbody><tr><th>Товаров в каталоге</th>${brandStats.map(stat => `<td>${stat.items.length}</td>`).join('')}</tr><tr><th>Средняя текущая цена</th>${brandStats.map(stat => `<td>${escapeHtml(stat.price)}</td>`).join('')}</tr><tr><th>Средний рейтинг товаров</th>${brandStats.map(stat => `<td>${escapeHtml(stat.rating)}</td>`).join('')}</tr><tr><th>Товары</th>${brandStats.map(stat => `<td>${stat.items.map(item => escapeHtml(item.name)).join('<br>')}</td>`).join('')}</tr><tr><th>Действие</th>${brandStats.map(stat => `<td><button type="button" class="text-button" data-brand-remove="${brands.indexOf(stat.brand)}">Убрать ×</button></td>`).join('')}</tr></tbody></table></div>` : '';
}


function renderOrders() {
  const orders = state.orders;
  $('#ordersLoginButton').classList.toggle('hidden', Boolean(state.user));
  $('#ordersList').classList.toggle('hidden', !orders.length);
  $('#emptyOrders').classList.toggle('hidden', Boolean(orders.length));
  $('#ordersList').innerHTML = orders.map(order => `<article class="order-card"><div class="order-meta-block"><div class="order-number">${escapeHtml(order.id)}</div><div class="order-date">${dateLabel(order.createdAt)}</div></div><div class="order-items-line">${order.items.map(item => `${escapeHtml(item.name)} · ${item.quantity} шт.`).join('<br>')}<div class="order-address">${escapeHtml(order.address)}</div></div><div class="order-status-block"><span class="order-status"><i></i>${escapeHtml(order.status)}</span><div class="order-row-actions"><button data-support="${escapeHtml(order.id)}">Написать в поддержку →</button></div></div><div class="order-total">${rub(order.total)}<small>${order.payment === 'card' ? 'Оплата картой' : 'При получении'}</small></div></article>`).join('');
}

function renderAccount() {
  const content = $('#accountContent');
  $('#logoutButton').classList.toggle('hidden', !state.user);
  if (!state.user) {
    content.innerHTML = `<div class="account-summary"><div class="account-avatar">F</div><div><h3>Добро пожаловать в FORMA</h3><p>Войдите, чтобы смотреть историю заказов, сохранять вещи и получать уведомления.</p></div><span class="role-label">Гость</span></div><div style="padding-top:22px"><button class="primary-button" style="max-width:260px" data-auth-open="login">Войти или создать аккаунт</button></div>`;
    return;
  }
  const unread = state.notifications.filter(item => !item.read).length;
  content.innerHTML = `<div class="account-summary"><div class="account-avatar">${escapeHtml(state.user.name.slice(0, 1).toUpperCase())}</div><div><h3>${escapeHtml(state.user.name)}</h3><p>${escapeHtml(state.user.email)}${state.user.phone ? `<br>${escapeHtml(state.user.phone)}` : ''}</p></div><span class="role-label">${roleName(state.user.role)}</span></div><div class="account-links"><button class="account-link" data-view="orders">История заказов <span>${state.orders.length} →</span></button><button class="account-link" data-view="saved">Избранные товары <span>${savedIds().length} →</span></button><button class="account-link" data-notifications-open>Уведомления <span>${unread ? `${unread} новых` : '→'}</span></button><button class="account-link" data-view="chat">Написать в поддержку <span>→</span></button></div>`;
}

function renderNotifications() {
  const list = $('#notificationsList');
  if (!state.user) { list.innerHTML = '<div class="no-notifications">Войдите, чтобы видеть обновления по заказам и сообщения.</div>'; return; }
  if (!state.notifications.length) { list.innerHTML = '<div class="no-notifications">Новых уведомлений пока нет.</div>'; return; }
  list.innerHTML = state.notifications.map(item => `<article class="notification-item${item.read ? '' : ' unread'}"><div><b>${escapeHtml(item.title)}</b><p>${escapeHtml(item.text)}</p><time>${shortDate(item.createdAt)}</time></div>${item.read ? '' : `<button data-notification-read="${item.id}">Прочитать</button>`}</article>`).join('');
}

function renderCart() {
  const content = $('#cartContent');
  if (!state.cart.length) { content.innerHTML = '<div class="cart-empty">Корзина ждёт хорошую вещь.<br>Выберите что-нибудь в каталоге.</div>'; return; }
  const total = state.cart.reduce((sum, item) => sum + item.currentPrice * item.quantity, 0);
  const lines = state.cart.map(item => `<div class="cart-line"><img src="${imgUrl(item.image, 240)}" alt="${escapeHtml(item.name)}"><div><div class="product-kicker">${escapeHtml(item.brand)}</div><div class="cart-line-name">${escapeHtml(item.name)}</div><div class="cart-line-meta">${rub(item.currentPrice)} за шт.</div><div class="quantity-control"><button data-quantity="${item.id}" data-delta="-1" aria-label="Уменьшить">−</button><span>${item.quantity}</span><button data-quantity="${item.id}" data-delta="1" aria-label="Увеличить">+</button></div></div><div class="cart-line-right"><span class="cart-line-price">${rub(item.currentPrice * item.quantity)}</span><button class="remove-line" data-remove="${item.id}">Убрать</button></div></div>`).join('');
  const personName = state.user?.name ?? '';
  const personPhone = state.user?.phone ?? '';
  content.innerHTML = `${lines}<div class="cart-total"><span>Итого · ${state.cart.reduce((sum, item) => sum + item.quantity, 0)} шт.</span><b>${rub(total)}</b></div><p class="cart-hint">${total >= 10000 ? 'Доставка за наш счёт.' : `До бесплатной доставки осталось ${rub(10000 - total)}.`} Сумма зафиксируется при оформлении.</p><form class="checkout-form" id="checkoutForm"><h3>Доставка и оплата</h3><div class="field"><label for="checkoutName">Имя получателя</label><input id="checkoutName" name="name" minlength="2" maxlength="100" value="${escapeHtml(personName)}" autocomplete="name" required></div><div class="field"><label for="checkoutPhone">Телефон</label><input id="checkoutPhone" name="phone" type="tel" minlength="10" maxlength="32" value="${escapeHtml(personPhone)}" placeholder="+7 900 000-00-00" autocomplete="tel" required></div><div class="field"><label for="checkoutAddress">Адрес доставки</label><input id="checkoutAddress" name="address" minlength="8" maxlength="240" placeholder="Город, улица, дом, квартира" autocomplete="street-address" required></div><div class="field"><label>Способ оплаты</label><div class="payment-switch"><label><input type="radio" name="payment" value="card" checked> Картой онлайн</label><label><input type="radio" name="payment" value="cash"> При получении</label></div></div><div class="field"><label for="checkoutComment">Комментарий к заказу</label><textarea id="checkoutComment" name="comment" maxlength="500" placeholder="Подъезд, удобное время, пожелания"></textarea></div><button class="primary-button" type="submit">Оформить заказ · ${rub(total)}</button><p class="drawer-auth-note">Можно оформить без аккаунта или <button type="button" class="text-button" data-auth-open="login">войти</button> для истории покупок.</p></form>`;
}

function openOverlay(id) {
  const overlay = document.getElementById(id);
  overlay.classList.add('open');
  overlay.setAttribute('aria-hidden', 'false');
  document.body.style.overflow = 'hidden';
}
function closeOverlay(id) {
  const overlay = document.getElementById(id);
  overlay.classList.remove('open');
  overlay.setAttribute('aria-hidden', 'true');
  if (!$('.overlay.open')) document.body.style.overflow = '';
  if (id === 'productOverlay') currentProductId = null;
}
function openCart() { renderCart(); openOverlay('cartOverlay'); }

function renderProductDetails(id) {
  const product = productById(id);
  if (!product) return;
  const discount = product.stock > 0 && product.stock < 3;
  const price = product.currentPrice ?? product.price;
  const staff = ['moderator', 'admin'].includes(state.user?.role);
  const reviews = product.reviews ?? [];
  const reviewsMarkup = reviews.length ? reviews.map(review => `<article class="review"><div class="review-head"><b>${escapeHtml(review.author)} <span style="color:#d79b47">${'★'.repeat(review.rating)}</span></b><time>${escapeHtml(review.date)}</time></div><p>${escapeHtml(review.text)}</p>${review.reply ? `<div class="review-reply"><b>FORMA:</b> ${escapeHtml(review.reply)}</div>` : ''}${staff && !review.reply ? `<form class="reply-form" data-review-reply="${review.id}"><input name="reply" maxlength="500" placeholder="Ответить на отзыв" required><button>Ответить</button></form>` : ''}</article>`).join('') : '<div class="review" style="grid-column:1/-1;color:#818a81;font-size:13px">Пока нет отзывов. Поделитесь впечатлением после покупки.</div>';
  const waitlist = product.stock === 0 ? `<form class="waitlist-form" id="waitlistForm"><div class="field"><label for="waitEmail">Почта для уведомления о поступлении</label><input id="waitEmail" type="email" name="email" value="${escapeHtml(state.user?.email ?? '')}" placeholder="you@example.com" required></div><button class="primary-button">В лист ожидания</button></form>` : '';
  const reviewsSection = `<section class="reviews-block"><div class="reviews-heading"><h3>Отзывы</h3><span class="product-kicker">${reviews.length} отзывов</span></div><div class="review-list">${reviewsMarkup}</div>${state.user ? `<form class="review-form" id="reviewForm" data-product-id="${product.id}"><select name="rating" aria-label="Оценка"><option value="5">★★★★★</option><option value="4">★★★★☆</option><option value="3">★★★☆☆</option><option value="2">★★☆☆☆</option><option value="1">★☆☆☆☆</option></select><input name="text" minlength="5" maxlength="1000" placeholder="Ваше впечатление" required><button>Оставить отзыв</button></form>` : `<button class="text-button" style="margin-top:15px" data-auth-open="login">Войдите, чтобы оставить отзыв <span>→</span></button>`}</section>`;
  $('#productDetails').innerHTML = `<div class="detail-layout"><div class="detail-image"><img src="${imgUrl(product.image, 1000)}" alt="${escapeHtml(product.name)}"></div><div class="detail-info"><div class="eyebrow">${escapeHtml(product.category.toUpperCase())} · ${escapeHtml(product.color.toUpperCase())}</div><h2>${escapeHtml(product.name)}</h2><div class="detail-brand">${escapeHtml(product.brand)} · ${ratingText(product)}</div><div class="detail-price">${rub(price)}${discount ? `<del>${rub(product.price)}</del>` : ''}</div><div class="detail-stock${product.stock < 3 ? ' low' : ''}">${product.stock === 0 ? 'Сейчас нет в наличии' : discount ? `Осталось ${product.stock} шт. · скидка 30%` : `В наличии · ${product.stock} шт.`}</div><p class="detail-description">${escapeHtml(product.description)}</p><div class="spec-list">${Object.entries(product.specs ?? {}).map(([key, value]) => `<div class="spec-row"><span>${escapeHtml(key)}</span><b>${escapeHtml(value)}</b></div>`).join('')}</div>${product.stock > 0 ? `<div class="detail-actions"><button class="primary-button" data-add="${product.id}">Добавить в корзину</button><button class="small-outline${savedIds().includes(product.id) ? ' saved-active' : ''}" data-save="${product.id}" aria-pressed="${savedIds().includes(product.id)}">${savedIds().includes(product.id) ? '♥ В избранном' : '♡ В избранное'}</button></div>` : waitlist}<div class="detail-actions"><button class="small-outline" data-compare="${product.id}">Добавить к сравнению</button><button class="small-outline" data-like="${product.id}">${product.liked ? '♥ Нравится' : '♡ Нравится'} · ${product.likedBy?.length ?? 0}</button></div></div>${reviewsSection}</div>`;
}

function openProduct(id) { currentProductId = id; renderProductDetails(id); openOverlay('productOverlay'); }

function openAuth(mode = 'login') {
  authMode = mode;
  renderAuth();
  openOverlay('authOverlay');
}

function renderAuth() {
  const content = $('#authContent');
  if (authMode === 'forgot' || authMode === 'reset') {
    const reset = authMode === 'reset';
    content.innerHTML = `<div class="eyebrow">ВОССТАНОВЛЕНИЕ ДОСТУПА</div><h2 id="authTitle">${reset ? 'Новый пароль' : 'Не помните пароль?'}</h2><p class="auth-intro">${reset ? 'Введите почту, код восстановления и новый пароль.' : 'Укажите почту аккаунта, чтобы запросить код восстановления.'}</p><form class="auth-form" id="authForm" data-mode="${authMode}"><div class="field"><label for="authEmail">Электронная почта</label><input id="authEmail" name="email" type="email" maxlength="254" autocomplete="email" required></div>${reset ? '<div class="field"><label for="resetCode">Код восстановления</label><input id="resetCode" name="code" inputmode="numeric" minlength="6" maxlength="6" required></div>' : ''}${reset ? '<div class="field"><label for="authPassword">Новый пароль</label><input id="authPassword" name="password" type="password" minlength="8" maxlength="100" autocomplete="new-password" required></div>' : ''}<button class="primary-button">${reset ? 'Сохранить пароль' : 'Получить код'}</button></form><div class="auth-secondary"><button data-auth-open="login">← Вернуться ко входу</button>${!reset ? '<button data-auth-mode="reset">У меня есть код</button>' : ''}</div>`;
    return;
  }
  const register = authMode === 'register';
  content.innerHTML = `<div class="eyebrow">МАГАЗИН FORMA</div><h2 id="authTitle">${register ? 'Создать аккаунт' : 'С возвращением'}</h2><p class="auth-intro">${register ? 'Сохраняйте любимое и следите за заказами.' : 'Войдите, чтобы посмотреть историю и продолжить покупки.'}</p><div class="auth-switch"><button data-auth-mode="login" class="${!register ? 'active' : ''}">Войти</button><button data-auth-mode="register" class="${register ? 'active' : ''}">Регистрация</button></div><form class="auth-form" id="authForm" data-mode="${authMode}">${register ? '<div class="field"><label for="authName">Ваше имя</label><input id="authName" name="name" minlength="2" maxlength="80" autocomplete="name" required></div>' : ''}<div class="field"><label for="authEmail">Электронная почта</label><input id="authEmail" name="email" type="email" maxlength="254" autocomplete="email" required></div>${register ? '<div class="field"><label for="authPhone">Телефон</label><input id="authPhone" name="phone" type="tel" minlength="10" maxlength="32" autocomplete="tel"></div>' : ''}<div class="field"><label for="authPassword">Пароль</label><input id="authPassword" name="password" type="password" minlength="8" maxlength="100" autocomplete="${register ? 'new-password' : 'current-password'}" required></div><button class="primary-button">${register ? 'Создать аккаунт' : 'Войти'}</button></form>${!register ? '<div class="auth-secondary"><span></span><button data-auth-mode="forgot">Забыли пароль?</button></div><div class="quick-login"><span>Быстрый вход</span><div><button type="button" data-quick-login="customer">Пользователь</button><button type="button" data-quick-login="moderator">Модератор</button><button type="button" data-quick-login="admin">Администратор</button></div></div>' : ''}`;
}

function renderAdmin() {
  if (state.user?.role !== 'admin') return;
  $('#staffRoleLabel').textContent = roleName(state.user.role);
  $('#usersAdminTab').classList.toggle('hidden', state.user.role !== 'admin');
  $$('.admin-tab').forEach(button => button.classList.toggle('active', button.dataset.adminTab === activeAdminTab));
  $('#adminOrdersCount').textContent = state.orders.length;
  const host = $('#adminContent');
  if (activeAdminTab === 'orders') {
    const orderRows = state.orders.map(order => `<tr><td><b>${escapeHtml(order.id)}</b><div class="order-date">${dateLabel(order.createdAt)}</div></td><td>${escapeHtml(order.customerName)}<div class="order-date">${escapeHtml(order.phone)}</div></td><td>${order.items.map(item => `${escapeHtml(item.name)} × ${item.quantity}`).join('<br>')}<div class="order-date">${rub(order.total)} · ${escapeHtml(order.address)}</div></td><td><select data-order-status="${escapeHtml(order.id)}">${['Принят','Собирается','Передан курьеру','Доставлен','Отменён'].map(status => `<option ${order.status === status ? 'selected' : ''}>${status}</option>`).join('')}</select></td><td><input data-order-address="${escapeHtml(order.id)}" value="${escapeHtml(order.address)}" aria-label="Адрес доставки"></td><td><button class="admin-save" data-order-save="${escapeHtml(order.id)}">Сохранить</button><button class="admin-save" data-support="${escapeHtml(order.id)}">Обращение</button><button class="delete-action" data-order-delete="${escapeHtml(order.id)}">Удалить</button></td></tr>`).join('');
    host.innerHTML = `<div class="admin-table-wrap"><table class="admin-table"><thead><tr><th>ЗАКАЗ</th><th>ПОКУПАТЕЛЬ</th><th>СОСТАВ</th><th>СТАТУС</th><th>АДРЕС</th><th>ДЕЙСТВИЯ</th></tr></thead><tbody>${orderRows || '<tr><td colspan="6" style="padding:35px 0;color:#889088">Заказов пока нет.</td></tr>'}</tbody></table></div>`;
  } else if (activeAdminTab === 'products') {
    host.innerHTML = `<div class="admin-table-wrap"><table class="admin-table"><thead><tr><th>ТОВАР</th><th>КАТЕГОРИЯ</th><th>ЦЕНА, ₽</th><th>ОСТАТОК</th><th>ДЕЙСТВИЕ</th></tr></thead><tbody>${state.products.map(product => `<tr><td><div class="admin-product-name"><img src="${imgUrl(product.image, 120)}" alt=""><span>${escapeHtml(product.name)}</span></div></td><td>${escapeHtml(product.category)}</td><td><input type="number" min="1" step="100" value="${product.price}" data-product-price="${product.id}" aria-label="Цена"></td><td><input type="number" min="0" step="1" value="${product.stock}" data-product-stock="${product.id}" aria-label="Остаток"></td><td><button class="admin-save" data-product-save="${product.id}">Сохранить</button></td></tr>`).join('')}</tbody></table></div>`;
  } else if (activeAdminTab === 'users' && state.user.role === 'admin') {
    const adminCount = state.users.filter(person => person.role === 'admin').length;
    host.innerHTML = `<p class="admin-role-help">Последний администратор защищён от смены роли. Чтобы изменить его роль, сначала назначьте другого администратора.</p><div class="admin-table-wrap"><table class="admin-table"><thead><tr><th>ПОЛЬЗОВАТЕЛЬ</th><th>ЭЛЕКТРОННАЯ ПОЧТА</th><th>ТЕЛЕФОН</th><th>РОЛЬ</th><th>ДЕЙСТВИЕ</th></tr></thead><tbody>${state.users.map(person => { const lastAdmin = person.role === 'admin' && adminCount === 1; return `<tr><td><b>${escapeHtml(person.name)}</b></td><td>${escapeHtml(person.email)}</td><td>${escapeHtml(person.phone || '—')}</td><td><select data-user-role="${escapeHtml(person.id)}" ${lastAdmin ? 'disabled title="Сначала назначьте другого администратора"' : ''}>${[['customer','Покупатель'],['moderator','Модератор'],['admin','Администратор']].map(([value,label]) => `<option value="${value}" ${person.role === value ? 'selected' : ''}>${label}</option>`).join('')}</select></td><td><button class="admin-save" data-role-save="${escapeHtml(person.id)}" ${lastAdmin ? 'disabled' : ''}>Сохранить</button></td></tr>`; }).join('')}</tbody></table></div>`;
  }
}

function renderChatRooms() {
  const orders = state.orders;
  const rooms = orders.map(order => `<button class="chat-room${currentRoom === order.id ? ' active' : ''}" data-room="${escapeHtml(order.id)}"><span class="room-avatar" style="background:#59798a">№</span><span><b>Заказ ${escapeHtml(order.id)}</b><small>${escapeHtml(order.status)}</small></span></button>`).join('');
  $('#supportRooms').innerHTML = rooms || '<div style="padding:4px 16px;color:#9aa19a;font-size:13px">Заказов пока нет</div>';
  $$('.chat-room', $('.chat-sidebar')).forEach(button => button.classList.toggle('active', button.dataset.room === currentRoom));
}

function renderMessages(messages) {
  const host = $('#chatMessages');
  if (!messages.length) {
    host.innerHTML = currentRoom === 'general' ? '<div class="chat-welcome">Здравствуйте! Напишите нам, если нужна помощь с выбором. Мы ответим здесь.</div>' : '<div class="chat-welcome">Напишите вопрос по этому заказу. Мы ответим в этом диалоге.</div>';
    return;
  }
  host.innerHTML = messages.map(message => `<article class="chat-message${message.userId === state.user?.id ? ' mine' : ''}"><span class="chat-message-meta">${escapeHtml(message.name)} · ${new Date(message.createdAt).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })}</span>${escapeHtml(message.text)}</article>`).join('');
  host.scrollTop = host.scrollHeight;
}

async function loadRoom(roomId) {
  currentRoom = roomId;
  renderChatRooms();
  const order = state.orders.find(item => item.id === roomId);
  $('#chatTitle').textContent = order ? `Поддержка · ${order.id}` : 'Команда FORMA';
  $('#chatSubtitle').textContent = order ? `${order.status} · ${rub(order.total)}` : 'Общий вопрос';
  try { const messages = await request(`/api/chat?room=${encodeURIComponent(roomId)}`); if (currentRoom === roomId && currentView === 'chat') renderMessages(messages); } catch (error) { showError(error); }
}
function startChatPolling() {
  stopChatPolling();
  chatTimer = setInterval(async () => {
    if (currentView !== 'chat') return;
    const roomId = currentRoom;
    try { const messages = await request(`/api/chat?room=${encodeURIComponent(roomId)}`); if (currentRoom === roomId && currentView === 'chat') renderMessages(messages); } catch { /* Polling retries on the next interval. */ }
  }, 2200);
}
function stopChatPolling() { if (chatTimer) clearInterval(chatTimer); chatTimer = null; }

async function addToCart(id) {
  try { await request('/api/cart', { method: 'POST', body: { productId: id, quantity: 1 } }); await refresh(); toast('Добавлено в корзину'); }
  catch (error) { showError(error); }
}
async function toggleProductAction(id, action) {
  try { await request(`/api/products/${id}/${action}`, { method: 'POST', body: {} }); await refresh(); if (currentProductId) renderProductDetails(currentProductId); toast(action === 'save' ? (savedIds().includes(id) ? 'Сохранено в избранном' : 'Убрано из избранного') : action === 'like' ? 'Оценка обновлена' : 'Готово'); }
  catch (error) { showError(error); }
}

document.addEventListener('click', async event => {
  const target = event.target.closest('button, [data-product]');
  if (!target) return;
  if (target.dataset.view) return setView(target.dataset.view);
  if (target.dataset.authOpen) { closeOverlay('productOverlay'); return openAuth(target.dataset.authOpen); }
  if (target.dataset.authMode) { authMode = target.dataset.authMode; return renderAuth(); }
  if (target.dataset.quickLogin) {
    const accounts = { customer: ['hello@forma.store', 'forma2026'], moderator: ['team@forma.store', 'team2026'], admin: ['admin@forma.store', 'admin2026'] };
    const account = accounts[target.dataset.quickLogin];
    if (account) { $('#authEmail').value = account[0]; $('#authPassword').value = account[1]; $('#authForm').requestSubmit(); }
    return;
  }
  if (target.dataset.close) return closeOverlay(target.dataset.close);
  if (target.id === 'cartButton') return openCart();
  if (target.id === 'notificationButton' || target.hasAttribute('data-notifications-open')) { renderNotifications(); return openOverlay('notificationsOverlay'); }
  if (target.id === 'accountButton') return setView('account');
  if (target.id === 'ordersLoginButton') return openAuth('login');
  if (target.id === 'logoutButton') {
    try { const result = await request('/api/auth/logout', { method: 'POST', body: {} }); state.csrf = result.csrf; currentRoom = 'general'; await refresh(); setView('catalog'); toast('Вы вышли из аккаунта'); } catch (error) { showError(error); }
    return;
  }
  if (target.dataset.category) { activeCategory = target.dataset.category; $('#searchInput').value = ''; setView('catalog'); return; }
  if (target.dataset.categoryFilter) { activeCategory = target.dataset.categoryFilter; return renderCatalog(); }
  if (target.dataset.product) return openProduct(target.dataset.product);
  if (target.dataset.add) return addToCart(target.dataset.add);
  if (target.dataset.save) return toggleProductAction(target.dataset.save, 'save');
  if (target.dataset.like) return toggleProductAction(target.dataset.like, 'like');
  if (target.dataset.compare) {
    const id = target.dataset.compare;
    const product = productById(id);
    if (!product) return;
    if (compareIds.includes(id)) compareIds = compareIds.filter(item => item !== id);
    else if (compareIds.length && comparisonCategory(productById(compareIds[0])) !== comparisonCategory(product)) return toast('Сравнивайте товары одного вида: например, наушники с наушниками.', true);
    else if (compareIds.length >= 4) return toast('Можно сравнить не больше четырёх товаров', true);
    else compareIds.push(id);
    localStorage.setItem('forma_compare', JSON.stringify(compareIds)); renderAll();
    if (currentProductId) renderProductDetails(currentProductId);
    return toast(compareIds.includes(id) ? 'Добавлено к сравнению' : 'Убрано из сравнения');
  }
  if (target.dataset.compareRemove) { compareIds = compareIds.filter(id => id !== target.dataset.compareRemove); localStorage.setItem('forma_compare', JSON.stringify(compareIds)); return renderAll(); }
  if (target.id === 'clearCompare') { compareIds = []; localStorage.setItem('forma_compare', '[]'); return renderAll(); }
  if (target.id === 'brandCompareClear') { brandCompareCategory = ''; brandCompareSelection = []; return renderBrandCompare(); }
  if (target.hasAttribute('data-brand-remove')) {
    const brands = [...new Set(state.products.filter(product => product.category === brandCompareCategory).map(product => product.brand).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'ru'));
    brandCompareSelection = brandCompareSelection.filter(brand => brand !== brands[Number(target.dataset.brandRemove)]);
    return renderBrandCompare();
  }
  if (target.dataset.quantity) {
    const line = state.cart.find(item => item.id === target.dataset.quantity);
    if (!line) return;
    try { await request(`/api/cart/${line.id}`, { method: 'PATCH', body: { quantity: line.quantity + Number(target.dataset.delta) } }); await refresh(); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.remove) {
    try { await request(`/api/cart/${target.dataset.remove}`, { method: 'PATCH', body: { quantity: 0 } }); await refresh(); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.notificationRead) {
    try { await request(`/api/notifications/${target.dataset.notificationRead}`, { method: 'PATCH', body: {} }); await refresh(); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.support) { currentRoom = target.dataset.support; setView('chat'); return; }
  if (target.dataset.room) { return loadRoom(target.dataset.room); }
  if (target.dataset.adminTab) { activeAdminTab = target.dataset.adminTab; return renderAdmin(); }
  if (target.dataset.orderSave) {
    const id = target.dataset.orderSave;
    const status = $(`[data-order-status="${CSS.escape(id)}"]`).value;
    const address = $(`[data-order-address="${CSS.escape(id)}"]`).value.trim();
    if (address.length < 8 || address.length > 240) return toast('Адрес должен содержать от 8 до 240 символов', true);
    try { await request(`/api/orders/${id}`, { method: 'PATCH', body: { status, address } }); await refresh(); toast('Заказ обновлён'); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.orderDelete) {
    if (!confirm(`Удалить заказ ${target.dataset.orderDelete}?`)) return;
    try { await request(`/api/orders/${target.dataset.orderDelete}`, { method: 'DELETE' }); await refresh(); toast('Заказ удалён'); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.productSave) {
    const id = target.dataset.productSave;
    const priceInput = $(`[data-product-price="${CSS.escape(id)}"]`);
    const stockInput = $(`[data-product-stock="${CSS.escape(id)}"]`);
    const price = Number(priceInput.value);
    const stock = Number(stockInput.value);
    if (!priceInput.value.trim() || !stockInput.value.trim() || !Number.isSafeInteger(price) || price <= 0 || !Number.isSafeInteger(stock) || stock < 0) return toast('Укажите целую положительную цену и целый неотрицательный остаток', true);
    try { await request(`/api/admin/products/${id}`, { method: 'POST', body: { price, stock } }); await refresh(); toast('Остаток и цена обновлены'); }
    catch (error) { showError(error); }
    return;
  }
  if (target.dataset.roleSave) {
    const id = target.dataset.roleSave;
    const role = $(`[data-user-role="${CSS.escape(id)}"]`).value;
    try { await request(`/api/users/${id}/role`, { method: 'PATCH', body: { role } }); await refresh(); toast('Роль пользователя изменена'); }
    catch (error) { showError(error); }
  }
});

document.addEventListener('submit', async event => {
  const form = event.target;
  if (form.id === 'authForm') {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    const mode = form.dataset.mode;
    try {
      if (mode === 'login' || mode === 'register') {
        const result = await request(`/api/auth/${mode}`, { method: 'POST', body: data });
        state.csrf = result.csrf;
        currentRoom = 'general';
        await refresh();
        closeOverlay('authOverlay');
        setView(result.user.role === 'admin' ? 'admin' : 'catalog');
        toast(mode === 'register' ? 'Аккаунт создан' : 'Вы вошли в аккаунт');
      } else if (mode === 'forgot') {
        const result = await request('/api/auth/forgot', { method: 'POST', body: data });
        toast(result.recoveryCode ? `Код восстановления: ${result.recoveryCode}` : result.message);
        authMode = 'reset';
        renderAuth();
        $('#authEmail').value = data.email;
      } else {
        await request('/api/auth/reset', { method: 'POST', body: data });
        toast('Пароль изменён. Теперь можно войти.');
        authMode = 'login'; renderAuth(); $('#authEmail').value = data.email;
      }
    } catch (error) { showError(error); }
    return;
  }
  if (form.id === 'checkoutForm') {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    try {
      const { order } = await request('/api/orders', { method: 'POST', body: data });
      await refresh(); closeOverlay('cartOverlay');
      toast(`Заказ ${order.id} оформлен`);
      if (state.user) setView('orders');
    } catch (error) { showError(error); }
    return;
  }
  if (form.id === 'reviewForm') {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    data.productId = form.dataset.productId;
    data.rating = Number(data.rating);
    try { await request('/api/reviews', { method: 'POST', body: data }); await refresh(); toast('Спасибо за отзыв'); }
    catch (error) { showError(error); }
    return;
  }
  if (form.matches('[data-review-reply]')) {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    try { await request(`/api/reviews/${form.dataset.reviewReply}/reply`, { method: 'POST', body: data }); await refresh(); toast('Ответ опубликован'); }
    catch (error) { showError(error); }
    return;
  }
  if (form.id === 'waitlistForm') {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    try { await request(`/api/products/${currentProductId}/waitlist`, { method: 'POST', body: data }); await refresh(); toast('Напишем, когда товар появится'); }
    catch (error) { showError(error); }
    return;
  }
  if (form.id === 'chatForm') {
    event.preventDefault();
    const input = $('#chatInput');
    const text = input.value.trim();
    if (!text) return;
    input.value = '';
    const roomId = currentRoom;
    try { await request('/api/chat', { method: 'POST', body: { text, roomId } }); if (currentRoom === roomId && currentView === 'chat') await loadRoom(roomId); }
    catch (error) { showError(error); input.value = text; }
    return;
  }
  if (form.id === 'newsletterForm') {
    event.preventDefault();
    form.reset();
    toast('Почта добавлена в список новостей');
  }
});

$('#searchInput').addEventListener('input', () => { if (currentView !== 'catalog') setView('catalog'); else renderCatalog(); });
$('#brandSelect').addEventListener('change', renderCatalog);
$('#sortSelect').addEventListener('change', renderCatalog);
['priceMin', 'priceMax'].forEach(id => $(`#${id}`).addEventListener('input', renderCatalog));
['colorFilter', 'typeFilter', 'materialFilter', 'availableFilter', 'discountFilter'].forEach(id => $(`#${id}`).addEventListener('change', renderCatalog));
$('#brandCompareCategory').addEventListener('change', event => { brandCompareCategory = event.target.value; brandCompareSelection = []; renderBrandCompare(); });
$('#brandCompareChoices').addEventListener('change', event => {
  if (!event.target.matches('[data-brand-index]')) return;
  const brands = [...new Set(state.products.filter(product => product.category === brandCompareCategory).map(product => product.brand).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'ru'));
  const brand = brands[Number(event.target.dataset.brandIndex)];
  if (!brand) return;
  if (event.target.checked && brandCompareSelection.length >= 4) { event.target.checked = false; return toast('Можно сравнить не больше четырёх брендов', true); }
  const selectedIndex = event.target.dataset.brandIndex;
  brandCompareSelection = event.target.checked ? [...brandCompareSelection, brand] : brandCompareSelection.filter(item => item !== brand);
  renderBrandCompare();
  $(`[data-brand-index="${selectedIndex}"]`)?.focus();
});
function resetCatalogFilters() {
  activeCategory = 'Все';
  $('#searchInput').value = ''; $('#brandSelect').value = 'Все'; $('#sortSelect').value = 'featured';
  ['priceMin', 'priceMax', 'colorFilter', 'typeFilter', 'materialFilter'].forEach(id => $(`#${id}`).value = '');
  ['availableFilter', 'discountFilter'].forEach(id => $(`#${id}`).checked = false);
  renderCatalog();
}
$('#resetFilters').addEventListener('click', resetCatalogFilters);
$('#clearCatalogFilters').addEventListener('click', resetCatalogFilters);
document.addEventListener('click', event => {
  if (event.target.classList.contains('overlay')) closeOverlay(event.target.id);
});
document.addEventListener('keydown', event => {
  if (event.key === 'Escape') { const overlay = $('.overlay.open'); if (overlay) closeOverlay(overlay.id); }
});

refresh().then(() => { if (state.user?.role === 'admin') setView('admin'); }).catch(showError);
