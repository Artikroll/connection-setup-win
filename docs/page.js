'use strict';
const copyButton = document.querySelector('#copy');
const label = copyButton.querySelector('span');
const manual = document.querySelector('#manual');
const statusLine = document.querySelector('#desc');

// The public site has no subscription of its own. Only accept the expected Gist format.
function currentSubscription() {
  const match = /^#([a-z0-9][a-z0-9-]{0,38})\.([a-f0-9]{32})$/i.exec(window.location.hash);
  return match ? 'https://gist.githubusercontent.com/' + match[1] + '/' + match[2] + '/raw/subscription.json' : null;
}
function resetPage() {
  manual.value = '';
  manual.hidden = true;
  copyButton.disabled = !currentSubscription();
  copyButton.classList.remove('ok');
  label.textContent = 'Скопировать подписку';
  statusLine.textContent = copyButton.disabled
    ? 'Открой полную личную ссылку из сообщения, включая часть после #.'
    : 'Нажми один раз. Вставлять ссылку вручную не нужно.';
}
copyButton.addEventListener('click', async () => {
  const value = currentSubscription();
  if (!value) return resetPage();
  try {
    await navigator.clipboard.writeText(value);
    if (value !== currentSubscription()) return resetPage();
    label.textContent = 'Готово, скопировано';
    copyButton.classList.add('ok');
    manual.hidden = true;
    manual.value = '';
    statusLine.textContent = 'Теперь открой скачанный файл. Пока ничего другого не копируй.';
  } catch {
    manual.hidden = false;
    manual.value = value;
    manual.focus();
    manual.select();
    statusLine.textContent = 'Браузер не разрешил копирование. Нажми Ctrl + C, пока ссылка выделена.';
  }
});
manual.addEventListener('click', () => manual.select());
window.addEventListener('hashchange', resetPage);
resetPage();
