const fmt = p => `<div class="item card">
  <div class="thumb"><img src="${p.image}" alt="" onerror="this.style.display='none'"></div>
  <div><div class="meta">${p.category} · ${p.date}</div><h3>${p.title}</h3><p>${p.summary}</p></div></div>`;

async function loadPosts() {
  const r = await fetch('data/posts.json');
  return r.json();
}

async function renderList(el, limit) {
  try {
    let posts = await loadPosts();
    if (limit) posts = posts.slice(0, limit);
    el.innerHTML = posts.map(p => `<a href="post.html?id=${p.id}">${fmt(p)}</a>`).join('');
  } catch (e) {
    el.innerHTML = '<p class="meta">글을 불러오려면 로컬 서버(예: npx serve)로 열어주세요.</p>';
  }
}

async function renderPost(el) {
  const id = Number(new URLSearchParams(location.search).get('id'));
  try {
    const p = (await loadPosts()).find(x => x.id === id);
    if (!p) { el.innerHTML = '<p>글을 찾을 수 없어요.</p><a class="btn" href="news.html">목록으로</a>'; return; }
    document.title = p.title + ' - 멍냥 대모험';
    el.innerHTML = `<span class="tag">${p.category}</span><h1>${p.title}</h1><div class="meta">${p.date}</div>
      <div class="cover"><img src="${p.image}" alt="" onerror="this.parentNode.style.display='none'"></div>
      <div class="body">${p.content}</div><a class="btn" href="news.html">목록으로</a>`;
  } catch (e) {
    el.innerHTML = '<p class="meta">글을 불러오려면 로컬 서버(예: npx serve)로 열어주세요.</p>';
  }
}
