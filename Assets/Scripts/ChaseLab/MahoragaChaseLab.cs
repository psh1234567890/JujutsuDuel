using System;
using System.IO;
using JujutsuDuel.Diagnostics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace JujutsuDuel.ChaseLab
{
    public sealed class MahoragaChaseLab : MonoBehaviour
    {
        [SerializeField] private GameObject mahoragaPrefab;
        [SerializeField] private GameObject gojoModel;
        [SerializeField] private AnimationClip gojoIdle;
        [SerializeField] private Material gojoMaterial;
        [SerializeField] private Material wallMaterial;
        [SerializeField] private Material overheadMaterial;

        private ChaseGrid[] grids;
        private GameObject obstacleRoot;
        private int visibleScenario = -1;
        private ChaseTrial trial;
        private Transform hunter;
        private Transform target;
        private LineRenderer path;
        private LineRenderer targetPath;
        private Material pathMaterial;
        private int scenario;
        private int algorithm;
        private bool running;
        private float phase;
        private Vector3 previousHunter;
        private Vector3 previousTarget;
        private string status = "Select a scenario and algorithm.";
        private readonly Button[] scenarioButtons = new Button[ChaseArena.All.Length];
        private readonly Button[] algorithmButtons = new Button[ChaseTrial.Modes.Length];
        private Button playButton;
        private Button saveButton;
        private Button stopButton;
        private Text readout;
        private Font uiFont;

        public void Configure(GameObject mahoraga, GameObject gojo, AnimationClip idle, Material material, Material wall, Material overhead)
        {
            mahoragaPrefab = mahoraga;
            gojoModel = gojo;
            gojoIdle = idle;
            gojoMaterial = material;
            wallMaterial = wall;
            overheadMaterial = overhead;
        }

        public static ChaseGrid[] BuildGrids(GameObject prefab)
        {
            CharacterController body = prefab.GetComponent<CharacterController>();
            return Array.ConvertAll(ChaseArena.All, arena => new ChaseGrid(arena, body.radius, body.height));
        }

        private void Start()
        {
            grids = BuildGrids(mahoragaPrefab);
            hunter = MakeVisual(mahoragaPrefab, "Mahoraga");
            target = MakeVisual(gojoModel, "Gojo");
            var tail = hunter.GetComponentInChildren<MahoragaTailShapeController>();
            // The combat prefab binds the body at runtime via its tail controller.
            if (tail != null && tail.body != null && tail.baselineMesh != null)
                tail.body.sharedMesh = tail.baselineMesh;

            GameObject gojo = target.GetChild(0).gameObject;
            if (gojoIdle != null) gojoIdle.SampleAnimation(gojo, 0f);
            foreach (Renderer renderer in gojo.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                Array.Fill(materials, gojoMaterial);
                renderer.sharedMaterials = materials;
            }

            pathMaterial = new Material(Shader.Find("Sprites/Default"));
            path = MakeLine("Calculated route", new Color(0.22f, 0.95f, 1f), 0.075f);
            targetPath = MakeLine("Recorded Gojo route", new Color(1f, 0.65f, 0.30f, 0.65f), 0.045f);
            CreateControls();
            ResetTrial();
        }

        private Transform MakeVisual(GameObject prefab, string label)
        {
            var container = new GameObject(label + " actor");
            container.transform.SetParent(transform);
            container.SetActive(false);
            GameObject model = Instantiate(prefab, container.transform);
            foreach (MonoBehaviour behavior in model.GetComponentsInChildren<MonoBehaviour>(true))
                behavior.enabled = false;
            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
                animator.applyRootMotion = false;
            container.SetActive(true);
            return container.transform;
        }

        private LineRenderer MakeLine(string label, Color color, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform);
            line.sharedMaterial = pathMaterial;
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.positionCount = 0;
            line.numCapVertices = 3;
            return line;
        }

        private void ResetTrial()
        {
            ChaseArena arena = ChaseArena.All[scenario];
            if (visibleScenario != scenario) ShowArena(arena);
            trial = new ChaseTrial(grids[scenario], arena, algorithm);
            phase = 0f;
            previousHunter = hunter.position = trial.Hunter;
            previousTarget = target.position = ChaseGrid.Position(trial.Target);
            targetPath.positionCount = trial.TargetRoute.Count;
            for (int i = 0; i < trial.TargetRoute.Count; i++)
                targetPath.SetPosition(i, ChaseGrid.Position(trial.TargetRoute[i]) + Vector3.up * 0.32f);
            DrawPath();
            RefreshControls();
        }

        private void ShowArena(ChaseArena arena)
        {
            if (obstacleRoot != null)
            {
                obstacleRoot.SetActive(false);
                Destroy(obstacleRoot);
            }
            obstacleRoot = new GameObject(arena.Name + " geometry");
            obstacleRoot.transform.SetParent(transform);
            for (int i = 0; i < arena.Obstacles.Length; i++)
            {
                Bounds box = arena.Obstacles[i];
                GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obstacle.name = box.min.y > 0 ? "Overhead obstacle" : "Wall";
                obstacle.transform.SetParent(obstacleRoot.transform);
                obstacle.transform.position = box.center;
                obstacle.transform.localScale = box.size;
                obstacle.GetComponent<Renderer>().sharedMaterial = box.min.y > 0 ? overheadMaterial : wallMaterial;
            }
            visibleScenario = scenario;
        }

        private void Update()
        {
            if (!running) return;
            phase += Time.unscaledDeltaTime;
            while (phase >= ChaseTrial.StepSeconds && !trial.Finished)
            {
                phase -= ChaseTrial.StepSeconds;
                previousHunter = trial.Hunter;
                previousTarget = ChaseGrid.Position(trial.Target);
                trial.Advance();
                DrawPath();
            }
            Vector3 hunterPosition = trial.Hunter;
            Vector3 targetPosition = ChaseGrid.Position(trial.Target);
            float progress = trial.Finished ? 1f : phase / ChaseTrial.StepSeconds;
            ShowMove(hunter, previousHunter, hunterPosition, progress);
            ShowMove(target, previousTarget, targetPosition, progress);
            if (trial.Finished)
            {
                running = false;
                status = trial.Captured ? "Approached Gojo." : "Time limit reached.";
            }
            RefreshControls();
        }

        private static void ShowMove(Transform actor, Vector3 previous, Vector3 next, float progress)
        {
            actor.position = Vector3.Lerp(previous, next, progress);
            Vector3 heading = Vector3.ProjectOnPlane(next - previous, Vector3.up);
            if (heading.sqrMagnitude > 0.001f) actor.rotation = Quaternion.LookRotation(heading);
        }

        private void DrawPath()
        {
            Vector3 lift = Vector3.up * 0.18f;
            if (trial.HasDirectPath)
            {
                path.positionCount = 2;
                path.SetPosition(0, trial.Hunter + lift);
                path.SetPosition(1, ChaseGrid.Position(trial.Target) + lift);
                return;
            }

            if (trial.Route.Count == 0)
            {
                path.positionCount = 0;
                return;
            }
            int remaining = trial.Route.Count - trial.RouteIndex;
            path.positionCount = remaining + 1;
            path.SetPosition(0, trial.Hunter + Vector3.up * 0.18f);
            for (int i = 0; i < remaining; i++)
                path.SetPosition(i + 1, ChaseGrid.Position(trial.Route[trial.RouteIndex + i]) + Vector3.up * 0.18f);
        }

        private void CreateControls()
        {
            var input = new GameObject("Lab input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            input.transform.SetParent(transform);
            input.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();

            var canvasObject = new GameObject("Lab controls", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);

            var panel = new GameObject("Control panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.SetParent(canvasObject.transform, false);
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = new Vector2(0.24f, 1f);
            panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(0.085f, 0.11f, 0.15f);
            var layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 14, 14);
            layout.spacing = 5f;
            layout.childForceExpandHeight = false;

            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Label(panel.transform, "Mahoraga Chase Lab", 20, 32);
            Label(panel.transform, "Scenario", 15, 22);
            for (int i = 0; i < scenarioButtons.Length; i++)
            {
                int index = i;
                scenarioButtons[i] = Control(panel.transform, ChaseArena.All[i].Name, () =>
                {
                    scenario = index;
                    status = "Scenario selected.";
                    ResetTrial();
                });
            }
            Label(panel.transform, "Algorithm", 15, 22);
            for (int i = 0; i < algorithmButtons.Length; i++)
            {
                int index = i;
                algorithmButtons[i] = Control(panel.transform, ChaseTrial.Modes[i], () =>
                {
                    algorithm = index;
                    status = "Algorithm selected.";
                    ResetTrial();
                });
            }
            playButton = Control(panel.transform, "Play pursuit", () =>
            {
                running = true;
                status = "Running...";
                ResetTrial();
            });
            stopButton = Control(panel.transform, "Stop pursuit", () =>
            {
                running = false;
                status = "Stopped.";
                RefreshControls();
            });
            saveButton = Control(panel.transform, "Run 84 trials and save CSV", SaveMatrix);
            Label(panel.transform, "Cyan  Mahoraga   /   Amber  Gojo", 14, 24);
            readout = Label(panel.transform, "", 14, 230);
        }

        private Text Label(Transform parent, string caption, int size, int height)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.font = uiFont;
            text.text = caption;
            text.fontSize = size;
            text.color = Color.white;
            text.raycastTarget = false;
            if (height > 0) text.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private Button Control(Transform parent, string caption, UnityEngine.Events.UnityAction action)
        {
            var button = new GameObject(caption, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(parent, false);
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;
            button.targetGraphic = button.GetComponent<Image>();
            button.onClick.AddListener(action);
            Text label = Label(button.transform, caption, 15, 0);
            label.color = new Color(0.06f, 0.11f, 0.15f);
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            return button;
        }

        private void RefreshControls()
        {
            for (int i = 0; i < scenarioButtons.Length; i++)
                StyleChoice(scenarioButtons[i], i == scenario);
            for (int i = 0; i < algorithmButtons.Length; i++)
                StyleChoice(algorithmButtons[i], i == algorithm);
            playButton.interactable = saveButton.interactable = !running;
            stopButton.interactable = running;
            string motion = trial.HasDirectPath ? "Direct" : algorithm == ChaseTrial.DirectOnly ? "Direct obstructed" : "Detour";
            readout.text = $"Time {trial.ElapsedSeconds:F2}s   {motion}\n"
                + $"Direct {trial.DirectSteps}   Detour {trial.DetourSteps}   Stalled {trial.StalledSteps}\n"
                + $"Searches {trial.Searches}   Expanded {trial.Expanded}\n"
                + $"Reused {trial.Reused}   Travel {trial.TravelMeters:F1}m\n"
                + $"Search {trial.TotalSearchMs:F3}ms   Update {trial.TotalUpdateMs:F3}ms\n\n"
                + status;
        }

        private void StyleChoice(Button button, bool selected)
        {
            button.interactable = !running;
            button.targetGraphic.color = selected ? new Color(0.39f, 0.84f, 0.93f) : Color.white;
        }

        private void SaveMatrix()
        {
            try
            {
                string folder = Application.isEditor
                    ? Path.Combine(Directory.GetCurrentDirectory(), "Logs", "MahoragaChaseLab")
                    : Path.Combine(Application.persistentDataPath, "MahoragaChaseLab");
                var results = ChaseTrial.RunMatrix(grids, folder);
                status = "CSV saved\n" + Path.GetFileName(results.Pursuits) + "\n" + Path.GetFileName(results.Matched);
            }
            catch (Exception error)
            {
                status = error.Message;
                Debug.LogException(error);
            }
            RefreshControls();
        }

        private void OnDestroy()
        {
            if (pathMaterial != null) Destroy(pathMaterial);
        }
    }
}
