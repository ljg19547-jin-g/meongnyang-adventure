using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

namespace FourSeasons
{
    /// <summary>
    /// 게임 진행 흐름: (선택) 인트로 영상 → 인트로 시네마틱 → 타이틀 → 플레이.
    /// 화면 UI는 IMGUI로 그려서 별도 패키지 없이 동작한다.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public static GameFlow Instance { get; private set; }

        public Camera cam;
        public ThirdPersonCamera tpc;
        public ThirdPersonController player;
        public SeasonManager seasons;
        public Transform focusProxy;
        public ArmillarySphere armillary;
        public bool playIntro = true;
        public string introVideoFile = "intro.mp4";

        public CharacterAnimator[] characters;      // 0: 봄, 1: 여름, 2: 가을, 3: 겨울 (모두 여자 주인공)
        static readonly string[] CharNames = { "세아", "하리", "단아", "설아" };
        static readonly string[] CharSeason = { "봄", "여름", "가을", "겨울" };
        static readonly string[] CharDesc = { "꽃과 빛을 다루는 마법 기사", "파도와 햇살의 마법 기사", "단풍과 노을의 마법 기사", "눈꽃과 얼음의 마법 기사" };
        public string SelectedTitle { get { return CharNames[Mathf.Clamp(sel, 0, CharNames.Length - 1)] + " · " + CharSeason[Mathf.Clamp(sel, 0, CharSeason.Length - 1)] + " 마법 기사"; } }
        int sel;
        bool selConfirmed;
        bool selInputLocked;   // 자동 점검 중에는 선택 화면 입력 무시
        GUIStyle selTitleStyle;
        Vector3 selFromPos; Quaternion selFromRot;

        enum State { Video, Cinematic, Title, Select, Blend, Play }
        State state;
        float stateTime;
        float cinematicTime;
        float fade = 1f;

        Vector3 blendFromPos; Quaternion blendFromRot;
        const float BlendDuration = 1.8f;

        int shards;
        string toast; float toastUntil;

        VideoPlayer video;
        bool videoDone;

        Texture2D white;
        GUIStyle titleStyle, subStyle, hudBig, hudSmall, toastStyle, centerHint;

        public int Shards => shards;
        public bool IsPlaying => state == State.Play;
        float hurtFlash;
        bool cleared; float clearTime;
        public void Hurt() { hurtFlash = 0.35f; }

        void Awake() { Instance = this; }

        void Start()
        {
            white = Texture2D.whiteTexture;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-smoke") >= 0) playIntro = false;
            if (!playIntro) { BeginPlay(true); return; }

            // 인트로 영상: intro_1.mp4, intro_2.mp4 ... 를 차례로 이어 재생(없으면 intro.mp4 한 개)
            var clips = new System.Collections.Generic.List<string>();
            for (int i = 1; i <= 9; i++)
            {
                string pi = Path.Combine(Application.streamingAssetsPath, "intro_" + i + ".mp4");
                if (File.Exists(pi)) clips.Add(pi);
            }
            string single = Path.Combine(Application.streamingAssetsPath, introVideoFile);
            if (clips.Count == 0 && File.Exists(single)) clips.Add(single);
            if (clips.Count > 0) StartVideo(clips);
            else StartCinematic();
            var a = System.Environment.GetCommandLineArgs();
            int ia = System.Array.IndexOf(a, "-introshots");
            if (ia >= 0 && ia + 1 < a.Length) StartCoroutine(IntroShots(a[ia + 1], clips.Count));
        }

        /// <summary>점검용(-introshots 폴더): 인트로 영상을 재생하며 2초마다 화면을 저장하고, 영상이 끝나면 종료.</summary>
        System.Collections.IEnumerator IntroShots(string dir, int clipCount)
        {
            Directory.CreateDirectory(dir);
            Debug.Log("[INTRO] clips=" + clipCount);
            int n = 0;
            while (state == State.Video)
            {
                yield return new WaitForSeconds(2f);
                if (state != State.Video) break;
                yield return new WaitForEndOfFrame();
                var v = clipPlayers != null ? clipPlayers[clipCur] : null;
                Debug.Log("[INTRO] t=" + stateTime.ToString("F1") + " clip=" + (clipCur + 1) + " time=" + (v != null ? v.time.ToString("F1") : "-") + "/" + (v != null ? v.length.ToString("F1") : "-") + " playing=" + (v != null && v.isPlaying));
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "intro_" + (n++).ToString("00") + ".png"));
            }
            Debug.Log("[INTRO] video finished at " + stateTime.ToString("F1") + "s, state=" + state);
            // 영상 뒤 타이틀 장면도 1초 간격으로 저장(타이틀 상태가 된 뒤 2초까지)
            float titleAt = -1f;
            for (int k = 0; k < 40; k++)
            {
                yield return new WaitForSeconds(1f);
                yield return new WaitForEndOfFrame();
                if (state == State.Title && titleAt < 0f) titleAt = Time.time;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title_" + k.ToString("00") + ".png"));
                Debug.Log("[INTRO] after video k=" + k + " state=" + state + " cinematicTime=" + cinematicTime.ToString("F1"));
                if (titleAt >= 0f && Time.time - titleAt > 2f) break;
            }
            Application.Quit();
        }

        // ---- 인트로 영상(여러 클립을 0.7초 겹쳐 부드럽게 이어 붙인다)
        VideoPlayer[] clipPlayers;
        RenderTexture[] clipRts;
        int clipCur, clipPrev = -1;
        float clipSwitchTime, videoStartTime;
        const float ClipXFade = 0.7f;

        void StartVideo(System.Collections.Generic.List<string> paths)
        {
            state = State.Video; stateTime = 0f;
            clipPlayers = new VideoPlayer[paths.Count];
            clipRts = new RenderTexture[paths.Count];
            for (int i = 0; i < paths.Count; i++)
            {
                var go = new GameObject("IntroClip_" + (i + 1));
                go.transform.SetParent(transform, false);
                var v = go.AddComponent<VideoPlayer>();
                v.playOnAwake = false;
                v.source = VideoSource.Url;
                v.url = paths[i];
                clipRts[i] = new RenderTexture(1920, 1080, 0);
                v.renderMode = VideoRenderMode.RenderTexture;
                v.targetTexture = clipRts[i];
                v.audioOutputMode = VideoAudioOutputMode.Direct;
                v.isLooping = false;
                v.skipOnDrop = true;
                int idx = i;
                v.loopPointReached += _ => { if (idx == clipPlayers.Length - 1) videoDone = true; };
                v.errorReceived += (_, msg) =>
                {
                    Debug.LogWarning("[FourSeasons] intro clip error " + idx + ": " + msg);
                    if (idx == clipPlayers.Length - 1) videoDone = true; else NextClip();
                };
                v.Prepare();
                clipPlayers[i] = v;
            }
            clipCur = 0; clipPrev = -1;
            clipPlayers[0].Play();
            videoStartTime = Time.time;
            video = clipPlayers[0];
            fade = 0f;
        }

        void NextClip()
        {
            if (clipPlayers == null || clipCur + 1 >= clipPlayers.Length) return;
            clipPrev = clipCur; clipCur++;
            clipPlayers[clipCur].Play();
            clipSwitchTime = Time.time;
            video = clipPlayers[clipCur];
        }

        void UpdateVideo()
        {
            if (clipPlayers == null) return;
            var v = clipPlayers[clipCur];
            if (clipCur + 1 < clipPlayers.Length && v.isPlaying && v.length > 1.0 && v.time >= v.length - ClipXFade) NextClip();
            if (clipPrev >= 0 && Time.time - clipSwitchTime > ClipXFade + 0.2f) { clipPlayers[clipPrev].Stop(); clipPrev = -1; }
        }

        void StopVideo()
        {
            if (clipPlayers != null)
            {
                foreach (var v in clipPlayers) if (v != null) { v.Stop(); Destroy(v.gameObject); }
                foreach (var r in clipRts) if (r != null) { r.Release(); Destroy(r); }
            }
            clipPlayers = null; clipRts = null; video = null;
        }

        /// <summary>영상 화면: 검은 바탕 위에 현재 클립(전환 중이면 이전 클립과 교차), 시작·끝은 페이드.</summary>
        void DrawVideo(float W, float H)
        {
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, W, H), white);
            if (clipPlayers == null) { GUI.color = Color.white; return; }
            float k = clipPrev >= 0 ? Mathf.Clamp01((Time.time - clipSwitchTime) / ClipXFade) : 1f;
            var last = clipPlayers[clipPlayers.Length - 1];
            float outA = 1f;
            if (clipCur == clipPlayers.Length - 1 && last.length > 1.0) outA = Mathf.Clamp01((float)(last.length - last.time) / 0.9f);
            float inA = Mathf.Clamp01((Time.time - videoStartTime) / 0.8f);
            // 영상 오른쪽 아래의 생성 모델 표시가 보이지 않게 오른쪽·아래를 7%씩 잘라 화면에 맞춰 키운다(위·왼쪽 기준)
            float asp = 16f / 9f, rw = W, rh = W / asp;
            if (rh > H) { rh = H; rw = H * asp; }
            var dst = new Rect((W - rw) * 0.5f, (H - rh) * 0.5f, rw, rh);
            var uv = new Rect(0f, 0.07f, 0.93f, 0.93f);
            if (clipPrev >= 0)
            {
                GUI.color = new Color(1, 1, 1, inA);
                GUI.DrawTextureWithTexCoords(dst, clipRts[clipPrev], uv);
            }
            GUI.color = new Color(1, 1, 1, k * inA * outA);
            if (clipPlayers[clipCur].frame >= 0) GUI.DrawTextureWithTexCoords(dst, clipRts[clipCur], uv);
            GUI.color = Color.white;
        }

        bool endingMode;
        const float EndingDur = 7f;
        const float EndingTitleAt = 3.2f;

        /// <summary>u: 0~1. 왼쪽 앞에서 높게 시작해 호를 그리며 분수 정면 낮은 자리로 모인다.</summary>
        static void EvaluateEnding(float u, out Vector3 pos, out Vector3 look)
        {
            float k = Mathf.SmoothStep(0f, 1f, u);
            Vector3 p0 = new Vector3(-34f, 10f, -50f), p1 = new Vector3(-14f, 4.2f, -40f), p2 = new Vector3(0f, 5.2f, -27f);
            Vector3 a = Vector3.Lerp(p0, p1, k), b = Vector3.Lerp(p1, p2, k);
            pos = Vector3.Lerp(a, b, k);
            look = Vector3.Lerp(new Vector3(0f, 8f, 0f), new Vector3(0f, 8.6f, 0f), k);
        }

        void StartCinematic()
        {
            StopVideo();
            state = State.Cinematic; stateTime = 0f; cinematicTime = 0f;
            seasons.focus = focusProxy;
            tpc.controlEnabled = false;
            player.controlEnabled = false;
            fade = 1f;
        }

        void StartSelect()
        {
            state = State.Select; stateTime = 0f;
            selFromPos = cam.transform.position; selFromRot = cam.transform.rotation;
            seasons.focus = player.transform;
            if (characters != null)
                for (int i = 0; i < characters.Length; i++)
                {
                    if (characters[i] == null) continue;
                    var h = Holder(i);
                    h.gameObject.SetActive(true);
                    // 플레이어가 어느 쪽을 보고 있든 월드 기준으로 나란히 세워 카메라(-Z 쪽)를 보게 한다
                    h.position = player.transform.position + new Vector3((i - (characters.Length - 1) * 0.5f) * 1.5f, 0f, 0f);
                    h.rotation = Quaternion.Euler(0f, 180f, 0f);
                }
            HighlightSelection();
        }

        public void DebugShowSelect()   // 자동 점검용: 선택 화면만 다시 띄운다
        {
            selConfirmed = false; selInputLocked = true;
            tpc.controlEnabled = false; player.controlEnabled = false;
            StartSelect();
        }

        int NearestCard(float mouseX)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; characters != null && i < characters.Length; i++)
            {
                if (characters[i] == null) continue;
                float d = Mathf.Abs(cam.WorldToScreenPoint(Holder(i).position).x - mouseX);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        Transform Holder(int i) { var t = characters[i].transform; return t.parent != null ? t.parent : t; }

        void HighlightSelection()
        {
            if (characters == null || sel >= characters.Length || characters[sel] == null) return;
            characters[sel].PlayOnce("cast", 1.1f, 0.1f);
        }

        void ApplySelection(int i)
        {
            selConfirmed = true;
            sel = i;
            if (characters == null || characters.Length == 0) return;
            for (int j = 0; j < characters.Length; j++)
            {
                if (characters[j] == null) continue;
                var h = Holder(j);
                h.gameObject.SetActive(j == i);
                h.localPosition = Vector3.zero;
                h.localRotation = Quaternion.identity;
            }
            if (player.model != null) player.model.localRotation = Quaternion.identity;
            player.charAnim = characters[i];
        }

        void BeginPlay(bool immediate)
        {
            if (!selConfirmed)
            {
                var args = System.Environment.GetCommandLineArgs();
                int argSel = 0;
                for (int ai = 0; ai + 1 < args.Length; ai++) if (args[ai] == "-char") int.TryParse(args[ai + 1], out argSel);
                ApplySelection(Mathf.Clamp(argSel, 0, (characters != null ? characters.Length : 1) - 1));
            }
            seasons.focus = player.transform;
            tpc.target = player.transform;
            tpc.SnapBehind(player.transform, 0f);
            if (immediate)
            {
                tpc.controlEnabled = true;
                tpc.ComputePose(out var p, out var r);
                cam.transform.SetPositionAndRotation(p, r);
                player.controlEnabled = true;
                fade = 0f;
                state = State.Play;
            }
            else
            {
                blendFromPos = cam.transform.position;
                blendFromRot = cam.transform.rotation;
                state = State.Blend; stateTime = 0f;
            }
        }

        bool AnyPressed()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
            if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) return true;
            if (Gamepad.current != null)
            {
                var g = Gamepad.current;
                if (g.buttonSouth.wasPressedThisFrame || g.startButton.wasPressedThisFrame || g.buttonEast.wasPressedThisFrame) return true;
            }
            return false;
        }

        void Update()
        {
            stateTime += Time.deltaTime;
            switch (state)
            {
                case State.Video:
                    UpdateVideo();
                    if ((stateTime > 0.5f && AnyPressed()) || videoDone || stateTime > 120f)
                    {
                        // 영상이 인트로를 대신하므로 3D 카메라 연출은 건너뛰고 광장 위 타이틀 장면으로 바로 이어진다
                        StartCinematic();
                        endingMode = true;
                        cinematicTime = 0f;
                    }
                    break;

                case State.Cinematic:
                    cinematicTime += Time.deltaTime;
                    if (endingMode)
                    {
                        // 영상 뒤 마무리 샷: 분수 정면으로 낮게 천천히 다가가며 하늘과 천구의를 크게 담는다
                        if (stateTime > 0.6f && AnyPressed() && cinematicTime < EndingDur) cinematicTime = EndingDur;
                        EvaluateEnding(Mathf.Clamp01(cinematicTime / EndingDur), out var epos, out var elook);
                        cam.transform.position = epos;
                        cam.transform.rotation = Quaternion.LookRotation((elook - epos).normalized, Vector3.up);
                        focusProxy.position = elook;
                        fade = Mathf.Clamp01(1f - stateTime / 1.6f);
                        if (cinematicTime >= EndingDur) { state = State.Title; stateTime = 0f; }
                        break;
                    }
                    if (stateTime > 0.6f && AnyPressed() && cinematicTime < IntroCinematic.TitleStart)
                    {
                        cinematicTime = IntroCinematic.TitleStart;   // 건너뛰기: 타이틀 직전으로
                    }
                    IntroCinematic.Evaluate(cinematicTime, out var pos, out var look);
                    cam.transform.position = pos;
                    cam.transform.rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
                    focusProxy.position = look;
                    // 시작/끝 페이드
                    fade = Mathf.Clamp01(1f - Mathf.Min(cinematicTime, stateTime) / 2.5f);
                    if (cinematicTime >= IntroCinematic.Duration) { state = State.Title; stateTime = 0f; }
                    break;

                case State.Title:
                    if (endingMode) { EvaluateEnding(1f, out pos, out look); }
                    else IntroCinematic.Evaluate(IntroCinematic.Duration, out pos, out look);
                    cam.transform.position = pos + new Vector3(Mathf.Sin(Time.time * 0.4f), Mathf.Sin(Time.time * 0.3f) * 0.4f, 0f) * 0.3f;
                    cam.transform.rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
                    if (stateTime > 1.0f && AnyPressed()) StartSelect();
                    break;

                case State.Select:
                    {
                        Vector3 pp = player.transform.position;
                        Vector3 cp = pp + new Vector3(0f, 1.45f, -3.7f);
                        Quaternion cr = Quaternion.LookRotation((pp + new Vector3(0f, 1.0f, 0f)) - cp, Vector3.up);
                        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stateTime / 1.4f));
                        cam.transform.SetPositionAndRotation(Vector3.Lerp(selFromPos, cp, k), Quaternion.Slerp(selFromRot, cr, k));
                        if (stateTime < 1.0f || selInputLocked) break;
                        var kb = Keyboard.current; var gp = Gamepad.current; var ms = Mouse.current;
                        int before = sel;
                        int nChar = characters != null ? characters.Length : 1;
                        if (kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) sel = Mathf.Max(0, sel - 1);
                        if (kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) sel = Mathf.Min(nChar - 1, sel + 1);
                        if (gp != null && (gp.dpad.left.wasPressedThisFrame || gp.leftStick.left.wasPressedThisFrame)) sel = Mathf.Max(0, sel - 1);
                        if (gp != null && (gp.dpad.right.wasPressedThisFrame || gp.leftStick.right.wasPressedThisFrame)) sel = Mathf.Min(nChar - 1, sel + 1);
                        bool click = ms != null && ms.leftButton.wasPressedThisFrame;
                        if (click) sel = NearestCard(ms.position.ReadValue().x);
                        if (sel != before) HighlightSelection();
                        bool confirm = click || (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                                       || (gp != null && gp.buttonSouth.wasPressedThisFrame);
                        if (confirm) { ApplySelection(sel); BeginPlay(false); Toast(CharNames[sel] + "(으)로 모험을 시작해요!", 3f); }
                    }
                    break;

                case State.Blend:
                    float t = Mathf.SmoothStep(0f, 1f, stateTime / BlendDuration);
                    tpc.ComputePose(out var tp, out var tr);
                    cam.transform.SetPositionAndRotation(Vector3.Lerp(blendFromPos, tp, t), Quaternion.Slerp(blendFromRot, tr, t));
                    if (stateTime >= BlendDuration)
                    {
                        tpc.controlEnabled = true;
                        player.controlEnabled = true;
                        state = State.Play;
                    }
                    break;
            }
        }

        public void OnShardCollected(int seasonIndex)
        {
            shards++;
            string[] names = { "봄", "여름", "가을", "겨울" };
            string n = (seasonIndex >= 0 && seasonIndex < 4) ? names[seasonIndex] : "계절";
            Toast(shards >= 4 ? "네 개의 계절 조각이 모였어요! 천구의가 깨어납니다" : n + "의 조각을 찾았어요 (" + shards + "/4)", 4f);
            if (shards >= 4) { cleared = true; clearTime = Time.time; }
            if (armillary != null) armillary.awakened = Mathf.Min(shards, 4);
            if (QuestManager.Instance != null) QuestManager.Instance.OnShard(seasonIndex);
        }

        public void Toast(string msg, float seconds) { toast = msg; toastUntil = Time.time + seconds; }

        // ---------- IMGUI ----------
        void EnsureStyles()
        {
            if (titleStyle != null) return;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "NanumGothic", "Apple SD Gothic Neo", "Arial" }, 32);
            GUIStyle Make(int size, FontStyle fs, TextAnchor a)
            {
                var s = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, fontStyle = fs, alignment = a, wordWrap = true };
                s.normal.textColor = Color.white;
                return s;
            }
            titleStyle = Make(80, FontStyle.Bold, TextAnchor.MiddleCenter);
            subStyle = Make(26, FontStyle.Normal, TextAnchor.MiddleCenter);
            hudBig = Make(34, FontStyle.Bold, TextAnchor.UpperLeft);
            hudSmall = Make(20, FontStyle.Normal, TextAnchor.UpperLeft);
            toastStyle = Make(30, FontStyle.Bold, TextAnchor.MiddleCenter);
            centerHint = Make(24, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        void DrawText(Rect r, string s, GUIStyle st, float alpha)
        {
            var shadow = new Color(0f, 0f, 0f, 0.6f * alpha);
            var old = st.normal.textColor;
            st.normal.textColor = shadow;
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, st);
            st.normal.textColor = new Color(1f, 0.97f, 0.9f, alpha);
            GUI.Label(r, s, st);
            st.normal.textColor = old;
        }

        void DrawCombatHud(float W, float H, float s)
        {
            var cm = cam != null ? cam : Camera.main;
            if (cm != null) Enemy.DrawBars(cm, white, s, hudSmall);
            var boss = Enemy.ActiveBoss(Vector3.zero);
            if (boss != null)
            {
                float bw = 760f * s, by = H * 0.14f;
                var br = new Rect(W / 2 - bw / 2 - 20 * s, by - 6 * s, bw + 40 * s, 92 * s);
                GameUI.Panel(br, new Color(0.08f, 0.06f, 0.14f, 0.82f), 22 * s);
                GameUI.Frame(br, Fx.SeasonColors[boss.season], 3 * s, 22 * s);
                GameUI.Txt(new Rect(br.x, by, br.width, 40 * s), "수호자 · " + boss.displayName + "  Lv." + (boss.level + 1), 26, new Color(1f, 0.95f, 0.85f), TextAnchor.MiddleCenter, true);
                GameUI.Bar(new Rect(W / 2 - bw / 2, by + 46 * s, bw, 24 * s), boss.Hp / boss.maxHp, Fx.SeasonColors[boss.season], new Color(0, 0, 0, 0.6f));
            }
        }

        void OnGUI()
        {
            EnsureStyles();
            float W = Screen.width, H = Screen.height;
            float s = H / 1080f;
            titleStyle.fontSize = Mathf.RoundToInt(96 * s);
            subStyle.fontSize = Mathf.RoundToInt(28 * s);
            hudBig.fontSize = Mathf.RoundToInt(38 * s);
            hudSmall.fontSize = Mathf.RoundToInt(22 * s);
            toastStyle.fontSize = Mathf.RoundToInt(32 * s);
            centerHint.fontSize = Mathf.RoundToInt(26 * s);

            if (state == State.Video)
            {
                DrawVideo(W, H);
                if (stateTime > 1.5f) DrawText(new Rect(0, H * 0.92f, W - 30 * s, H * 0.06f), "아무 키나 눌러 건너뛰기", hudSmall, 0.55f);
            }

            // 시네마 레터박스
            if (state == State.Cinematic || state == State.Title)
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, W, H * 0.09f), white);
                GUI.DrawTexture(new Rect(0, H * 0.91f, W, H * 0.09f), white);
                GUI.color = Color.white;
            }

            if (state == State.Cinematic || state == State.Title)
            {
                float a = 0f;
                if (state == State.Title) a = 1f;
                else if (endingMode) a = Mathf.Clamp01((cinematicTime - EndingTitleAt) / 2.5f);
                else if (cinematicTime > IntroCinematic.TitleStart) a = Mathf.Clamp01((cinematicTime - IntroCinematic.TitleStart) / 3f);
                if (a > 0f)
                {
                    DrawText(new Rect(0, H * 0.30f, W, H * 0.18f), "사계절 정원", titleStyle, a);
                    DrawText(new Rect(0, H * 0.46f, W, H * 0.06f), "FOUR SEASONS GARDEN", subStyle, a * 0.9f);
                }
                if (state == State.Title)
                {
                    float p = 0.55f + 0.45f * Mathf.Sin(Time.time * 3f);
                    DrawText(new Rect(0, H * 0.78f, W, H * 0.06f), "아무 키나 눌러 시작", centerHint, p);
                }
                else if (endingMode ? cinematicTime < EndingDur : cinematicTime < IntroCinematic.TitleStart)
                {
                    DrawText(new Rect(0, H * 0.92f, W - 30 * s, H * 0.06f), "아무 키나 눌러 건너뛰기", hudSmall, 0.6f);
                }
            }

            if (state == State.Play || state == State.Blend)
            {
                if (state == State.Play) DrawCombatHud(W, H, s);
                if (Time.time < toastUntil)
                {
                    float a = Mathf.Clamp01((toastUntil - Time.time) / 0.6f);
                    DrawText(new Rect(0, H * 0.22f, W, 60 * s), toast, toastStyle, a);
                }
            }

            if (state == State.Select && stateTime > 0.6f)
            {
                float a = Mathf.Clamp01((stateTime - 0.6f) / 0.8f);
                if (selTitleStyle == null) selTitleStyle = new GUIStyle(hudBig) { alignment = TextAnchor.MiddleCenter };
                DrawText(new Rect(0, H * 0.06f, W, H * 0.08f), "캐릭터 선택", selTitleStyle, a);
                var cmr = cam;
                for (int i = 0; characters != null && i < characters.Length; i++)
                {
                    if (characters[i] == null) continue;
                    Vector3 sp = cmr.WorldToScreenPoint(Holder(i).position);
                    float cx = sp.x;
                    bool on = i == sel;
                    var box = new Rect(cx - 170 * s, H * 0.74f, 340 * s, 96 * s);   // 두 카드 높이를 맞춘다
                    GUI.color = on ? new Color(1f, 0.85f, 0.45f, 0.85f * a) : new Color(0f, 0f, 0f, 0.45f * a);
                    GUI.DrawTexture(new Rect(box.x - 3, box.y - 3, box.width + 6, box.height + 6), white);
                    GUI.color = new Color(0.08f, 0.1f, 0.18f, 0.82f * a); GUI.DrawTexture(box, white); GUI.color = Color.white;
                    DrawText(new Rect(box.x, box.y + 6 * s, box.width, 44 * s), (on ? "▶ " : "") + CharNames[i] + "  (" + CharSeason[i] + ")", centerHint, a);
                    DrawText(new Rect(box.x, box.y + 50 * s, box.width, 36 * s), CharDesc[i], centerHint, a * 0.85f);
                }
                DrawText(new Rect(0, H * 0.93f, W, H * 0.05f), "← → 또는 클릭으로 고르고, Enter / Space / 클릭으로 결정", centerHint, a * 0.9f);
            }

            if (hurtFlash > 0f)
            {
                hurtFlash -= Time.deltaTime;
                GUI.color = new Color(0.9f, 0.1f, 0.1f, Mathf.Clamp01(hurtFlash / 0.35f) * 0.35f);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
            }

            if (cleared && Time.time - clearTime > 3.5f)
            {
                float a = Mathf.Clamp01((Time.time - clearTime - 3.5f) / 2f);
                GUI.color = new Color(0, 0, 0, 0.55f * a); GUI.DrawTexture(new Rect(0, H * 0.28f, W, H * 0.3f), white); GUI.color = Color.white;
                DrawText(new Rect(0, H * 0.31f, W, H * 0.14f), "계절의 균형을 되찾았어요", titleStyle, a);
                DrawText(new Rect(0, H * 0.46f, W, H * 0.06f), "천구의가 깨어났습니다 · 정원을 자유롭게 거닐어 보세요", subStyle, a);
            }

            if (fade > 0.001f)
            {
                GUI.color = new Color(0, 0, 0, fade);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
            }
        }
    }
}
