# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

"멍냥 대모험" — a Korean-language promo site for an arcade game (a dog and a cat looking for a new owner). It is a **vanilla static site**: no build step, no package manager, no tests, no linter. `.nojekyll` is present and the `origin` remote is GitHub (`meongnyang-adventure`), so it is meant to be served as-is (GitHub Pages).

## Running locally

`data/posts.json` is loaded with `fetch()`, so opening the HTML files via `file://` breaks the news list and post pages (the code shows a "open with a local server" message). Serve over HTTP:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/serve.ps1
```

This starts a tiny `HttpListener` server at http://localhost:5173/ (same as the `site` entry in `.claude/launch.json`, used by the Claude preview). It only maps `.html/.css/.js/.json/.png` — add a new extension to the `$types` table in `serve.ps1` if you introduce other asset types.

## Architecture

- Pages: `index.html` (home), `characters.html` (characters/world), `news.html` (post list), `post.html` (single post, selected by `?id=`). Header nav and footer are **copy-pasted into every page** (no includes), so a nav change must be made in all four files, including the `class="on"` active marker.
- All styling lives in `css/style.css`, driven by CSS variables in `:root` (warm beige/orange palette, `Jua` Google Font). Pages do not use inline `<style>`.
- `js/app.js` is the only script. It exposes `renderList(el, limit)` and `renderPost(el)`, called from small inline `<script>` tags at the bottom of the pages; both read `data/posts.json`.
- Blog content is data, not markup: add a post by prepending an object to `data/posts.json` (`id`, `category`, `date`, `title`, `summary`, `image`, `content`). `content` is injected with `innerHTML` as-is, with `\n\n` between paragraphs in the JSON. `post.html` finds the post by numeric `id`, so ids must stay unique.
- Images are in `images/` (`hero`, `dog`, `cat`, `monster`, `boss`, all `.png`) and referenced by relative path.

## Workflow notes

- `.claude/` and `ref/` are gitignored (local tooling and reference art only); don't rely on them being in the repo.
- New images are generated with Google Flow through Claude in Chrome using the project skill `.claude/skills/flow-image/SKILL.md` (agent chat in a Flow project, newest image model, download at 1K, then move the file into `images/`).
- Site copy is Korean; keep new text in Korean and in the existing friendly tone.
