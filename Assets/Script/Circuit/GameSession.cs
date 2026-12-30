using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CircuitGame
{
    /// <summary>
    /// 关卡总控：管两个阶段和生命值。
    ///
    /// 阶段 1 —— 接电阶段（WiringPhase）
    ///   主角不能动；玩家用鼠标从电源拖电线，接到继电器 / 电力门；
    ///   按 Enter 或点确认按钮结束。
    ///
    /// 阶段 2 —— 行动阶段（PlayPhase）
    ///   主角用方向键一格一格走；每走一格，电就从电源沿电线往前推进一格；
    ///   踩到已通电的格子掉一条命；穿过通电的电力门那一步多推进两格；
    ///   走到出口胜利，生命归零失败。
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public class GameSession : MonoBehaviour
    {
        public enum SessionPhase
        {
            WiringPhase = 0,
            PlayPhase = 1,
            Win = 2,
            Lose = 3
        }

        [Header("引用（留空会自动在场景里找）")]
        public GridLevel level;
        public StepPlayer player;
        public PowerGrid powerGrid;
        public WireInteraction wiring;
        public SimpleHud hud;
        [Tooltip("关卡内菜单（悬浮按钮 + 结算面板）。留空会自动找。")]
        public LevelMenu levelMenu;

        [Header("规则")]
        public int maxLives = 3;

        [Tooltip("这一关叫什么。开始页「继续游戏」会显示它。\n留空 = 直接显示场景名。")]
        public string levelDisplayName = "";
        [Tooltip("通关后「下一关」按钮跳哪个场景。\n把 Project 窗口里的 .unity 直接拖到这一格。\n留空 = 结算面板上不显示「下一关」按钮（最后一关就该留空）。")]
        public string nextLevelScene = "";
        [Tooltip("结算面板上「下一关」显示的名字。留空 = 直接显示场景名。")]
        public string nextLevelLabel = "";

        [Tooltip("按什么键确认接电完成。")]
        public KeyCode confirmKey = KeyCode.Return;
        [Tooltip("备用确认键（小键盘回车）。")]
        public KeyCode alternativeConfirmKey = KeyCode.KeypadEnter;
        [Tooltip("重开本关的按键。")]
        public KeyCode restartKey = KeyCode.R;

        [Header("摄像机")]
        [Tooltip("开始时自动把摄像机调成刚好装下整个关卡。")]
        public bool configureCamera = true;
        [Tooltip("给 HUD 留的边距。")]
        public float cameraPadding = 0.6f;
        [Tooltip("画面缩放：1 = 默认（能装下整个关卡），小于 1 拉近，大于 1 拉远。")]
        public float cameraZoom = 1f;

        /// <summary>上一次适配时窗口的宽高比，用来检测窗口被拉伸/最大化。</summary>
        private float lastCameraAspect = -1f;

        [Header("反馈")]
        public bool showFloatingDamageText = true;

        [Header("提示文字")]
        public string wiringMessage = "在电源上按住鼠标左键开始拖线，松手接上电器才会保留电线";
        public string playMessage = "电会随着你每一步从电源往前爬，别踩到已经通电的格子";

        public SessionPhase Phase { get; private set; }
        public int Lives { get; private set; }

        private string lastMessage;
        private bool resolvingHit;

        /// <summary>正在读档恢复。期间不许写档，否则会把自己刚读出来的东西又覆盖掉。</summary>
        private bool restoring;

        /// <summary>关卡已经正式开始（存档里的阶段 / 生命值才有意义）。</summary>
        private bool snapshotReady;

        /// <summary>掉命后回到哪一格（开局是出生点，之后跟着玩家推进）。</summary>
        public Vector2Int ReturnCell { get; private set; }

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        private void Awake()
        {
            if (level == null) level = Object.FindFirstObjectByType<GridLevel>();
            if (player == null) player = Object.FindFirstObjectByType<StepPlayer>();
            if (powerGrid == null) powerGrid = GetComponent<PowerGrid>();
            if (powerGrid == null) powerGrid = Object.FindFirstObjectByType<PowerGrid>();
            if (wiring == null) wiring = GetComponent<WireInteraction>();
            if (wiring == null) wiring = Object.FindFirstObjectByType<WireInteraction>();
            if (hud == null) hud = GetComponent<SimpleHud>();
            if (hud == null) hud = Object.FindFirstObjectByType<SimpleHud>();
            if (levelMenu == null) levelMenu = GetComponent<LevelMenu>();
            if (levelMenu == null) levelMenu = Object.FindFirstObjectByType<LevelMenu>();

            if (level == null || player == null)
            {
                Debug.LogError("[GameSession] 场景里缺少 GridLevel 或 StepPlayer，玩法无法启动。", this);
                enabled = false;
                return;
            }

            if (powerGrid == null)
                powerGrid = gameObject.AddComponent<PowerGrid>();

            powerGrid.Initialize(level);

            // 电线外观配置：没有就自动补一个，保证电线一定能显示出来
            WireStyle wireStyle = WireStyle.Find();
            if (wireStyle == null)
                wireStyle = gameObject.AddComponent<WireStyle>();

            if (wiring != null)
            {
                wiring.level = level;
                wiring.powerGrid = powerGrid;
                wiring.wireStyle = wireStyle;
                wiring.WireCreated += OnWireCreated;
                wiring.BuildFailed += OnBuildFailed;
            }

            if (player.LethalCheck == null)
                player.LethalCheck = powerGrid.IsCellLethal;

            player.SteppedOnPoweredCell -= OnPlayerSteppedOnLethalCell;
            player.SteppedOnPoweredCell += OnPlayerSteppedOnLethalCell;
            player.StepCompleted -= OnPlayerStepCompleted;
            player.StepCompleted += OnPlayerStepCompleted;

            // 电线增删都要更新存档，否则「继续游戏」会丢掉刚接的线
            powerGrid.WireRemoved -= OnWireRemoved;
            powerGrid.WireRemoved += OnWireRemoved;

            // 第一帧就把主角摆到该在的位置（见方法注释）
            PlacePlayerBeforeFirstFrame();
        }

        /// <summary>
        /// 开局第一帧就把主角摆好，避免「先出现在出生点、下一帧才跳到存档那一格」。
        ///
        /// StepPlayer 自己在 Awake 里已经站到出生格了；只有「继续游戏」进来的时候
        /// 需要改成存档里的那一格。真正的读档（电线 / 生命 / 阶段）还是在下面那个
        /// 等一帧的协程里做，因为那时候装置才全部 Start 完。
        /// 这里只挪位置，别的什么都不碰。
        /// </summary>
        private void PlacePlayerBeforeFirstFrame()
        {
            if (player == null || level == null || !level.IsBuilt) return;
            if (!LevelFlow.RestoreRequested) return;    // 不是继续游戏：出生点就是对的

            LevelState saved = LevelSnapshotStore.Load();
            if (saved == null) return;
            if (saved.sceneName != SceneManager.GetActiveScene().name) return;

            Vector2Int cell = new Vector2Int(saved.playerX, saved.playerY);
            if (!level.IsWalkable(cell) || level.IsObstacle(cell)) return;

            player.RepositionToCell(cell, true);
        }

        private void Start()
        {
            StartCoroutine(BeginLevelNextFrame());
        }

        private IEnumerator BeginLevelNextFrame()
        {
            // 等一帧，确保所有装置都完成 Start / 网格登记
            yield return null;

            // 网格设置和场景对不对得上，先体检一遍并打印到 Console
            LevelValidator.LogReport(level, player, false);

            // 开始页点了「继续游戏」→ 用存档恢复上一次的状态
            if (LevelFlow.RestoreRequested)
            {
                LevelFlow.RestoreRequested = false;

                LevelState saved = LevelSnapshotStore.Load();
                if (saved != null &&
                    saved.sceneName == SceneManager.GetActiveScene().name &&
                    TryApplyState(saved))
                {
                    Debug.Log("[关卡进度] 已恢复到上次退出的状态。");
                    yield break;
                }

                Debug.LogWarning("[关卡进度] 存档和当前关卡对不上，改为从头开始。");
            }

            BeginWiringPhase();
        }

        /// <summary>退出游戏 / 切到后台时再存一次，尽量不丢最后一点进度。</summary>
        private void OnApplicationQuit()
        {
            SaveSnapshot();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveSnapshot();
        }

        private void Update()
        {
            UpdateCameraFit();

            // 菜单 / 结算面板开着时，不处理键盘（否则按 R 会直接重开，看不到菜单）
            if (levelMenu != null && levelMenu.IsOpen) return;

            switch (Phase)
            {
                case SessionPhase.WiringPhase:
                    if (Input.GetKeyDown(confirmKey) ||
                        (alternativeConfirmKey != KeyCode.None && Input.GetKeyDown(alternativeConfirmKey)))
                        ConfirmBuild();
                    break;

                case SessionPhase.PlayPhase:
                    if (Input.GetKeyDown(restartKey)) RestartLevel();
                    break;

                case SessionPhase.Win:
                case SessionPhase.Lose:
                    if (Input.GetKeyDown(restartKey)) RestartLevel();
                    break;
            }
        }

        // ------------------------------------------------------------------
        // 阶段 1：接电
        // ------------------------------------------------------------------

        public void BeginWiringPhase()
        {
            Phase = SessionPhase.WiringPhase;
            Lives = Mathf.Max(1, maxLives);

            ResolveExitDevice();

            if (wiring != null) wiring.ClearAllWires();
            if (powerGrid != null) powerGrid.ResetPowerState(true);

            if (player != null)
            {
                player.AcceptInput = false;
                player.SetLives(Lives);
                player.Setup(level.SpawnCell);
                ReturnCell = player.SpawnCell;
            }

            ConfigureCamera();

            if (hud != null)
            {
                hud.SetVisible(true);
                hud.ShowBuildPhase(
                    hud.ComposeBuildStatus(0, wiringMessage),
                    ConfirmBuild,
                    "接电完成 (Enter)");
            }

            snapshotReady = true;
            SaveSnapshot();
        }

        /// <summary>按 Enter 或点按钮后调用：结束接电，主角可以动了。</summary>
        public void ConfirmBuild()
        {
            if (Phase != SessionPhase.WiringPhase) return;

            if (wiring != null) wiring.CancelDrag();

            Phase = SessionPhase.PlayPhase;
            lastMessage = playMessage;

            if (player != null) player.AcceptInput = true;

            if (hud != null)
            {
                hud.ShowPlayPhase(
                    hud.ComposePlayStatus(Lives, maxLives, lastMessage, true),
                    RestartLevel,
                    "重开本关 (R)");
            }

            SaveSnapshot();
        }

        // ------------------------------------------------------------------
        // 阶段 2：行动
        // ------------------------------------------------------------------

        /// <summary>每走完一格调用：推进一次通电。</summary>
        private void OnPlayerStepCompleted(Vector2Int cell)
        {
            if (Phase != SessionPhase.PlayPhase) return;

            // 走到出口 = 通关。
            // 出口本身不致命，所以必须在"走完一格"这里判 ——
            // 只靠"踩到致命格"的回调是永远不会触发的。
            if (IsExitCell(cell))
            {
                Win();
                return;
            }

            if (powerGrid == null) return;

            int budget = 1;

            // 穿过通电的电力门：这一格多推进两格
            // 门可能横跨好几格，所以用"覆盖查询"而不是只看锚点格
            CircuitDevice device = level.GetDeviceCovering(cell);
            PowerDoor door = device as PowerDoor;
            if (door != null && door.IsPowered)
                budget = door.PowerStepWhenPassed;

            powerGrid.Advance(budget);

            // 走到的这一格是安全的，就把它当作之后掉命的返回点，
            // 免得每次被电到都退回起点、反复卡在同一个地方。
            if (device == null && !powerGrid.IsCellPowered(cell))
                ReturnCell = cell;

            if (hud != null)
                hud.SetStatus(hud.ComposePlayStatus(Lives, maxLives, lastMessage, true));

            // 每走一格都落一次档：电已经往前爬了，这一步的状态必须存下来
            SaveSnapshot();
        }

        private void OnPlayerSteppedOnLethalCell(Vector2Int cell)
        {
            if (Phase != SessionPhase.PlayPhase) return;
            if (resolvingHit) return;

            // 走到出口优先判定胜利（出口本身不致命）
            if (IsExitCell(cell))
            {
                Win();
                return;
            }

            LoseOneLife(cell);
        }

        private void LoseOneLife(Vector2Int cell)
        {
            Lives--;
            if (player != null) player.SetLives(Lives);

            if (showFloatingDamageText && level != null)
                FloatingText.SpawnAt(level.CellCenter(cell), "-1", Color.red);

            if (Lives <= 0)
            {
                Lose();
                return;
            }

            if (hud != null)
                hud.SetStatus(hud.ComposePlayStatus(Lives, maxLives, "被电到了！退回安全位置。", true));

            if (player != null)
                player.RespawnWithFlicker(ReturnCell, 0.7f);

            SaveSnapshot();
        }

        private bool IsExitCell(Vector2Int cell)
        {
            if (level.GetDevice(cell) is LevelExit) return true;
            return cell == level.ExitCell;
        }

        public void Win()
        {
            if (Phase == SessionPhase.Win) return;
            Phase = SessionPhase.Win;

            // 这一关已经结束了，没有「继续」的意义 → 把关卡快照清掉
            LevelSnapshotStore.Clear();

            // 存档：标记这一关已通关，回到关卡选择页时下一关就解锁了
            string sceneName = SceneManager.GetActiveScene().name;
            GameProgress.MarkCleared(sceneName);

            if (player != null) player.AcceptInput = false;

            // 下一关：自己这个组件上配的场景。
            // 没配 / 没加进 Build Settings 就不给按钮，免得点了没反应。
            string nextScene = nextLevelScene;
            if (!string.IsNullOrEmpty(nextScene) && !LevelFlow.CanLoad(nextScene))
            {
                Debug.LogWarning("[关卡] 场景「" + SceneManager.GetActiveScene().name +
                                 "」的 GameSession 里「下一关」配的是「" + nextScene +
                                 "」，但 Build Settings 里没有这个场景，结算面板不显示下一关按钮。");
                nextScene = null;
            }

            if (levelMenu != null)
            {
                string label = string.IsNullOrEmpty(nextLevelLabel) ? nextScene : nextLevelLabel;
                levelMenu.ShowResult(true, Lives, maxLives, nextScene, label);
                return;
            }

            if (hud != null)
            {
                hud.ShowPlayPhase(
                    "关卡完成！\n剩余生命：" + Lives + "/" + maxLives + "\n按 R 或点按钮重开",
                    RestartLevel,
                    "再来一次 (R)");
            }
        }

        public void Lose()
        {
            if (Phase == SessionPhase.Lose) return;
            Phase = SessionPhase.Lose;

            // 失败 = 这一关结束了，不能再「继续」
            LevelSnapshotStore.Clear();

            if (player != null) player.AcceptInput = false;

            if (levelMenu != null)
            {
                levelMenu.ShowResult(false, Lives, maxLives, null, null);
                return;
            }

            if (hud != null)
            {
                hud.ShowPlayPhase(
                    "生命归零，关卡失败。\n按 R 或点按钮重开",
                    RestartLevel,
                    "重开本关 (R)");
            }
        }

        public void RestartLevel()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
                SceneManager.LoadScene(scene.buildIndex);
            else
                SceneManager.LoadScene(scene.name);
        }

        // ------------------------------------------------------------------
        // 事件
        // ------------------------------------------------------------------

        private void OnWireCreated(CircuitWire wire)
        {
            // 刚接好的线必须马上进存档，否则「继续游戏」回来会少一根
            SaveSnapshot();

            if (hud == null || Phase != SessionPhase.WiringPhase) return;
            int count = powerGrid != null ? powerGrid.Wires.Count : 0;
            string targetName = wire != null && wire.Target != null ? wire.Target.name : "装置";
            hud.SetStatus(hud.ComposeBuildStatus(count, "已接上 " + targetName));
        }

        private void OnBuildFailed(string message)
        {
            if (hud == null || Phase != SessionPhase.WiringPhase) return;
            int count = powerGrid != null ? powerGrid.Wires.Count : 0;
            hud.SetStatus(hud.ComposeBuildStatus(count, message));
        }

        /// <summary>电线被收掉 / 被清空时触发（ClearAllWires 也会走到这里）。</summary>
        private void OnWireRemoved(CircuitWire wire)
        {
            SaveSnapshot();
        }

        // ------------------------------------------------------------------
        // 关卡快照（开始页「继续游戏」用）
        // ------------------------------------------------------------------

        /// <summary>
        /// 把「这一关现在的样子」写进存档：
        /// 阶段、生命、主角位置、掉命返回点、每根电线的路径和通电进度。
        ///
        /// 触发时机：开局、接电完成、每接一根线、每走一格、掉一条命、
        /// 退出游戏 / 切到后台。通关或失败时反而会把存档清掉 —— 那一关已经结束了。
        /// </summary>
        private void SaveSnapshot()
        {
            if (!Application.isPlaying) return;
            if (restoring || !snapshotReady) return;
            if (level == null || player == null) return;

            if (Phase == SessionPhase.Win || Phase == SessionPhase.Lose)
            {
                LevelSnapshotStore.Clear();
                return;
            }

            var state = new LevelState();
            state.sceneName = SceneManager.GetActiveScene().name;
            state.displayName = string.IsNullOrEmpty(levelDisplayName) ? state.sceneName : levelDisplayName;

            state.phase = Phase == SessionPhase.PlayPhase ? 1 : 0;
            state.lives = Lives;
            state.maxLives = maxLives;

            state.playerX = player.CurrentCell.x;
            state.playerY = player.CurrentCell.y;
            state.returnX = ReturnCell.x;
            state.returnY = ReturnCell.y;

            state.wires = CollectWireStates();

            LevelSnapshotStore.Save(state);
        }

        private WireState[] CollectWireStates()
        {
            if (powerGrid == null) return new WireState[0];

            IReadOnlyList<CircuitWire> list = powerGrid.Wires;
            var result = new List<WireState>(list.Count);

            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire wire = list[i];
                // 半截线（没接到电器）本来就不算正式电线，不存
                if (wire == null || wire.IsDangling) continue;

                result.Add(new WireState
                {
                    sourceKey = LevelSnapshotStore.DeviceKey(wire.Source),
                    targetKey = LevelSnapshotStore.DeviceKey(wire.Target),
                    cells = LevelSnapshotStore.EncodeCells(wire.Cells),
                    progress = wire.Progress,
                    maxCells = wire.MaxCells == int.MaxValue ? 0 : wire.MaxCells
                });
            }

            return result.ToArray();
        }

        /// <summary>
        /// 按存档把这一关还原到退出时的样子。成功返回 true。
        /// 存档和当前场景对不上（关卡被改过、装置挪了位置）就返回 false，让调用方从头开始。
        /// </summary>
        private bool TryApplyState(LevelState state)
        {
            if (state == null || level == null || player == null) return false;

            restoring = true;
            try
            {
                // 生命值 / 阶段
                if (state.maxLives > 0) maxLives = state.maxLives;
                Lives = Mathf.Clamp(state.lives, 1, Mathf.Max(1, maxLives));
                Phase = state.phase == 1 ? SessionPhase.PlayPhase : SessionPhase.WiringPhase;

                ResolveExitDevice();

                // 电线：先清空，再按存档一根根重建
                if (wiring != null) wiring.ClearAllWires();
                else if (powerGrid != null) powerGrid.ClearAllWires();

                if (powerGrid != null)
                {
                    powerGrid.ResetPowerState(false);
                    RestoreWires(state);
                }

                // 主角：先走一遍标准 Setup（缩放 / 碰撞体都在里面算好），再挪到存档那一格
                player.Setup(level.SpawnCell);
                player.SetLives(Lives);

                Vector2Int cell = new Vector2Int(state.playerX, state.playerY);
                if (!IsCellUsable(cell))
                {
                    Debug.LogWarning("[关卡进度] 存档里的主角位置 " + cell +
                                     " 现在站不了，改回出生点。");
                    cell = level.SpawnCell;
                }
                player.RepositionToCell(cell, true);

                ReturnCell = new Vector2Int(state.returnX, state.returnY);
                if (!IsCellUsable(ReturnCell)) ReturnCell = cell;

                ConfigureCamera();

                // 阶段收尾：HUD、输入、拖线都按恢复到的阶段配好
                if (Phase == SessionPhase.PlayPhase)
                {
                    lastMessage = playMessage;
                    player.AcceptInput = true;

                    if (hud != null)
                    {
                        hud.SetVisible(true);
                        hud.ShowPlayPhase(
                            hud.ComposePlayStatus(Lives, maxLives, lastMessage, true),
                            RestartLevel,
                            "重开本关 (R)");
                    }
                }
                else
                {
                    player.AcceptInput = false;

                    int count = powerGrid != null ? powerGrid.Wires.Count : 0;
                    if (hud != null)
                    {
                        hud.SetVisible(true);
                        hud.ShowBuildPhase(
                            hud.ComposeBuildStatus(count, wiringMessage),
                            ConfirmBuild,
                            "接电完成 (Enter)");
                    }
                }

                if (wiring != null) wiring.RefreshVisuals();

                snapshotReady = true;
                return true;
            }
            finally
            {
                restoring = false;
            }
        }

        /// <summary>按存档重建每一根电线，并把通电进度放回去。</summary>
        private void RestoreWires(LevelState state)
        {
            if (powerGrid == null || state.wires == null) return;

            for (int i = 0; i < state.wires.Length; i++)
            {
                WireState saved = state.wires[i];
                if (saved == null) continue;

                CircuitDevice source = LevelSnapshotStore.FindDevice(level, saved.sourceKey);
                CircuitDevice target = LevelSnapshotStore.FindDevice(level, saved.targetKey);
                List<Vector2Int> cells = LevelSnapshotStore.DecodeCells(saved.cells);

                if (source == null || target == null || cells.Count < 2)
                {
                    Debug.LogWarning("[关卡进度] 有一根电线找不到两端的装置（" +
                                     saved.sourceKey + " → " + saved.targetKey + "），已跳过。");
                    continue;
                }

                Direction startDir;
                Direction endDir;
                if (!DirectionUtil.TryGetDirection(cells[0], cells[1], out startDir))
                    startDir = Direction.Up;
                if (!DirectionUtil.TryGetDirection(cells[cells.Count - 2], cells[cells.Count - 1], out endDir))
                    endDir = startDir;

                var wire = new CircuitWire(source, target, startDir, endDir, cells);
                wire.Progress = Mathf.Clamp(saved.progress, 0, cells.Count);
                if (saved.maxCells > 0) wire.MaxCells = saved.maxCells;

                powerGrid.RegisterCommittedWire(wire);
            }

            // 电停在哪儿，由每根线的 Progress 反推出来
            powerGrid.RecomputePoweredDevices();
        }

        /// <summary>这一格现在能不能站人（读档兜底用）。</summary>
        private bool IsCellUsable(Vector2Int cell)
        {
            if (level == null) return false;
            if (!level.Contains(cell)) return false;
            if (!level.IsWalkable(cell) || level.IsObstacle(cell)) return false;
            return player == null || player.CanStandAt(level, cell);
        }

        // ------------------------------------------------------------------
        // 摄像机 / 出口
        // ------------------------------------------------------------------

        /// <summary>
        /// 窗口比例一变就重新适配相机。
        ///
        /// 出 EXE 后玩家可以随意拖窗口大小，只算一次会把房间裁掉。
        /// 这个检查很便宜（只比一个 float），放在 Update 里没问题。
        /// </summary>
        private void UpdateCameraFit()
        {
            if (!configureCamera) return;
            if (Camera.main == null) return;

            float aspect = Camera.main.aspect;
            if (Mathf.Abs(aspect - lastCameraAspect) < 0.001f) return;

            lastCameraAspect = aspect;
            ConfigureCamera();
        }

        private void ConfigureCamera()
        {
            if (!configureCamera) return;
            if (Camera.main == null) return;

            Camera cam = Camera.main;
            cam.orthographic = true;

            Bounds room = level.RoomBounds;
            float aspect = cam.aspect > 0.01f ? cam.aspect : (16f / 9f);
            float halfH = room.extents.y + Mathf.Max(0f, cameraPadding);
            float halfWNeeded = room.extents.x + Mathf.Max(0f, cameraPadding);
            float verticalFromWidth = halfWNeeded / aspect;

            cam.orthographicSize = Mathf.Max(halfH, verticalFromWidth) *
                                   Mathf.Max(0.05f, cameraZoom);

            // 整关一屏装得下，摄像机固定对准房间中心，不需要跟随主角
            cam.transform.position = new Vector3(
                room.center.x, room.center.y, cam.transform.position.z);
        }

        private void ResolveExitDevice()
        {
            LevelExit exit = Object.FindFirstObjectByType<LevelExit>();
            if (exit == null) return;
            level.exitCell = exit.Cell;
        }
    }
}
