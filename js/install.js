// 모바일 버전을 "앱으로 설치" (홈 화면에 추가). 안드로이드 Chrome은 설치 창을 바로 띄우고,
// 아이폰/그 외 브라우저는 설치 방법을 안내해요.
(function () {
  var box = document.getElementById('appInstallBox');
  var btn = document.getElementById('appInstall');
  if (!box || !btn) return;
  var standalone = matchMedia('(display-mode: fullscreen)').matches || matchMedia('(display-mode: standalone)').matches || navigator.standalone;
  if (standalone) { box.style.display = 'none'; return; }
  var ios = /iPhone|iPad|iPod/i.test(navigator.userAgent);
  var deferred = null;
  if ('serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(function () {});
  window.addEventListener('beforeinstallprompt', function (e) { e.preventDefault(); deferred = e; });
  window.addEventListener('appinstalled', function () { box.style.display = 'none'; });
  btn.addEventListener('click', function () {
    if (deferred) {
      deferred.prompt();
      deferred.userChoice.then(function () { deferred = null; });
      return;
    }
    var msg = ios
      ? '아이폰 설치 방법\n\n1. Safari로 이 페이지를 열어요\n2. 아래쪽 공유 버튼(□↑)을 눌러요\n3. "홈 화면에 추가"를 누르면 끝!\n\n앱 아이콘으로 열면 주소창 없이 전체화면으로 플레이해요.'
      : '설치 방법\n\n안드로이드 Chrome에서 오른쪽 위 메뉴(⋮) → "앱 설치" 또는 "홈 화면에 추가"를 눌러 주세요.\n\n앱 아이콘으로 열면 주소창 없이 전체화면으로 플레이해요.\n(이미 설치했다면 홈 화면의 "멍냥" 아이콘을 눌러 주세요.)';
    alert(msg);
  });
})();
