// 설치(앱으로 추가)를 위한 최소 서비스 워커. 게임 파일은 브라우저 캐시/네트워크를 그대로 써요.
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', e => e.waitUntil(self.clients.claim()));
self.addEventListener('fetch', () => {});
