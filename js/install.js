// 모바일 버전을 "앱으로 설치" (홈 화면에 추가). 안드로이드 Chrome은 설치 창을 바로 띄우고,
// 아이폰(Safari)은 설치 창이 없어서 방법을 안내하고, 게임 화면을 바로 열어 주는 링크를 보여 줘요.
(function () {
  var box = document.getElementById('appInstallBox');
  var btn = document.getElementById('appInstall');
  if (!box || !btn) return;
  var standalone = matchMedia('(display-mode: fullscreen)').matches || matchMedia('(display-mode: standalone)').matches || navigator.standalone;
  if (standalone) { box.style.display = 'none'; return; }
  var ios = /iPhone|iPad|iPod/i.test(navigator.userAgent) || (navigator.maxTouchPoints > 1 && /Macintosh/.test(navigator.userAgent));
  var deferred = null;
  if ('serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(function () {});
  window.addEventListener('beforeinstallprompt', function (e) { e.preventDefault(); deferred = e; });
  window.addEventListener('appinstalled', function () { box.style.display = 'none'; });

  var iosSteps = '아이폰 설치 방법 (Safari)\n\n1. 설치용 게임 화면(아래 링크)을 Safari로 열어요\n2. 아래쪽 공유 버튼(□↑)을 눌러요\n3. 목록을 올려서 "홈 화면에 추가"를 눌러요\n4. 오른쪽 위 "추가"를 누르면 끝!\n\n홈 화면의 "멍냥" 아이콘으로 열면 주소창 없이 전체화면으로 플레이해요. 폰을 가로로 돌려 주세요.\n※ 크롬 등 다른 브라우저가 아니라 Safari에서 해야 해요.';
  if (ios) {
    btn.textContent = '📲 아이폰 설치 방법 보기';
    var p = box.querySelector('p');
    if (p) p.innerHTML = '아이폰은 <b>Safari</b>의 <b>공유 버튼(□↑) → 홈 화면에 추가</b>로 설치해요. 아래 링크를 먼저 열고 설치해 주세요.';
    var a = document.createElement('a');
    a.href = 'game/mobile.html'; a.className = 'btn';
    a.style.cssText = 'display:inline-block;margin:10px 0 0 8px;background:var(--card);color:var(--ink);box-shadow:0 4px 0 var(--line)';
    a.textContent = '🎮 설치용 게임 화면 열기';
    btn.parentNode.appendChild(a);
  }
  btn.addEventListener('click', function () {
    if (deferred) {
      deferred.prompt();
      deferred.userChoice.then(function () { deferred = null; });
      return;
    }
    alert(ios ? iosSteps
      : '설치 방법\n\n안드로이드 Chrome에서 오른쪽 위 메뉴(⋮) → "앱 설치" 또는 "홈 화면에 추가"를 눌러 주세요.\n\n앱 아이콘으로 열면 주소창 없이 전체화면으로 플레이해요.\n(이미 설치했다면 홈 화면의 "멍냥" 아이콘을 눌러 주세요.)');
  });
})();
