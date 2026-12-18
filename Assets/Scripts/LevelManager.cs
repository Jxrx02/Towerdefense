using UnityEngine.Rendering.Universal;
using LevelSelector;
using LevelSelector.Definitions;
using TowerDefense.Research;

namespace TowerDefense
{
    using System;
    using System.Collections;
    using UnityEngine;
    using UnityEngine.UI;

    public class LevelManager : MonoBehaviour
    {
        public static LevelManager instance;

        [Header("Current Game-Variables")]
        private bool doubleTime;
        public int cur_coins;
        public int start_coins = 35;
        public int cur_health;
        public int start_health = 20;
        public int wavesPerNight = 3;
        [Header("Frühstart-Bonus")]
        [Tooltip("Maximaler Bonus")]
        public int maxEarlyBonus = 120;

        [Header("GameObject-Linking")]
        public GameObject pauseCanvas;
        public GameObject gameCanvas;
        public GameObject deathScreen;
        public GameObject endScreen;

        public Text txt_money;
        public Text txt_health;

        [Header("Day / Night")]
        public GameObject dayScene;
        public GameObject nightScene;
        public Light2D sceneLight;

        [SerializeField] private float dayNightTransitionDuration = 1.5f;
        [SerializeField] private Color nightColor = new Color32(41, 62, 166, 255); // #13285B
        [SerializeField] private float nightIntensity =1.6f;
        [SerializeField] private Color dayColor = Color.white;
        
        [Tooltip("Text der den Frühstart-Bonus anzeigt, z.B. '+ 85 Gold'")]
        public Text txt_earlyBonus;
        [Tooltip("Button zum manuellen Starten der nächsten Welle")]
        public Button btn_startWave;

        public GameObject waveManager;
        public GameObject clickToStartGameObject;
        [SerializeField] private DialogCanvas dialogCanvasPrefab;

        [Header("Texture-Linking")]
        public Sprite img_doubleTime;
        public Sprite img_normspeed;
        public GameObject btn_image_fastForward;
        public Sprite img_pause;
        public Sprite img_play;
        public GameObject btn_image_pause;

        public Hero hero;

        // ── Frühstart-State ───────────────────────────────────────
        private float _earlyStartTimer = 0f;
        private bool _earlyStartActive = false;
        private Coroutine _earlyStartCoroutine;
        private StatDiffDisplay statDiffDisplay;

        // ── Level Runtime Stats ─────────────────────────────────────

        private float _levelStartTime;
        private int _enemiesKilled;
        private bool _levelFinished;
        
        public bool isDay = true;
        /// <summary>True nach Sieg oder Niederlage. Dann lässt sich das Pausemenü nicht mehr per Taste öffnen.</summary>
        public bool GameOver { get; private set; }
        private void Awake()
        {
            statDiffDisplay = GetComponent<StatDiffDisplay>();
            isDay = true;
            
        }

        void Start()
        {
            Actions.onEnemyReachedEnd  += LoseHealth;
            Actions.onEnemyDeath       += GainCoins;
            Actions.onLvlComplete      += LvlCompleted;
            Actions.onWaveSpawnComplete += OnWaveSpawnComplete;
            Actions.onHeroDeath += LoseHealth;

            // Neues Event: wird vom WaveManager gefeuert wenn eine Welle vollständig
            // besiegt wurde (alle Gegner tot/entkommen) → Frühstart-Fenster öffnen
            Actions.onWaveCleared      += OnWaveCleared;


            hero = GameObject.FindAnyObjectByType<Hero>();
                
            cur_health = start_health;
            cur_coins  = start_coins;
            UpdateStats();

            if (DialogCanvas.instance == null)  Instantiate(dialogCanvasPrefab);
            if (instance == null)               instance = this;
            else                                Destroy(gameObject);

            SetStartWaveButtonVisible(true);
            Time.timeScale = 1f;   

        }
        private void Update()
        {
            if (Time.timeScale == 0f) return;
 
            if (KeyBindings.Down(GameAction.FastForward))
                Button_DoubleTime();
 
            if (KeyBindings.Down(GameAction.StartWave) && btn_startWave != null && btn_startWave.gameObject.activeSelf)
                StartWaveButton();
        }
        
        private void OnDestroy()
        {
            Actions.onEnemyReachedEnd   -= LoseHealth;
            Actions.onEnemyDeath        -= GainCoins;
            Actions.onLvlComplete       -= LvlCompleted;
            Actions.onWaveSpawnComplete -= OnWaveSpawnComplete;
            Actions.onHeroDeath         -= LoseHealth;
            Actions.onWaveCleared       -= OnWaveCleared;
 
            if (instance == this) instance = null;
        }

        // ── Wave-Events ───────────────────────────────────────────

        private Boolean _allWavesSpawned = false;
        private int _waveIndex = 0;
        private bool _waitingForPlayerStart;
        
        private void OnWaveSpawnComplete()
        {
            _allWavesSpawned = true;
            
            Actions.onLvlComplete.Invoke();
        }

        /// <summary>
        /// Wird aufgerufen wenn alle Gegner einer Welle besiegt wurden.
        /// Startet das Frühstart-Fenster.
        /// </summary>

        private void OnWaveCleared()
        {
            if (_allWavesSpawned)
                return;

            if (_earlyStartCoroutine != null)
                StopCoroutine(_earlyStartCoroutine);

            _waveIndex++;

            isDay = (_waveIndex % wavesPerNight == 0);
            
            if (isDay)
            {
                // 3 Waves geschafft → neuer Tag
                SetDay();
                HealAllTowersAtDay();
                _earlyStartCoroutine = StartCoroutine(WaitForPlayerStart());
            }
            else
            {
                _earlyStartCoroutine = StartCoroutine(EarlyStartCountdown());
            }
        }
        private IEnumerator WaitForPlayerStart()
        {
            _waitingForPlayerStart = true;
            _earlyStartActive = false;

            SetStartWaveButtonVisible(true);

            while (_waitingForPlayerStart)
                yield return null;
        }
        private IEnumerator EarlyStartCountdown()
        {
            var waveManagerComponent = waveManager.GetComponent<WaveManager>();

            if (waveManagerComponent == null || waveManagerComponent.waveConfig == null)
            {
                Debug.LogError("WaveManager oder WaveConfig nicht gefunden.");
                yield break;
            }

            _earlyStartTimer = waveManagerComponent.waveConfig.timeBetweenWaves;
            _earlyStartActive = true;
            SetStartWaveButtonVisible(true);

            while (_earlyStartTimer > 0f)
            {
                _earlyStartTimer -= Time.deltaTime;
                UpdateEarlyBonusDisplay();
                yield return null;
            }

            // Zeit abgelaufen → nächste Welle startet automatisch ohne Bonus
            _earlyStartActive = false;
            SetStartWaveButtonVisible(false);
            TriggerNextWave(earlyBonus: 0);
        }

        /// <summary>
        /// Spieler klickt manuell auf „Welle starten" → Bonus wird ausbezahlt.
        /// Diesen Aufruf an den Button im Inspector hängen.
        /// </summary>
        public void StartWaveButton()
        {
            //wird nur 1x aufgerufen
            StartGame();
            
            if (_waitingForPlayerStart)
            {
                _waitingForPlayerStart = false;
                
                TriggerNextWave(0);
                SetStartWaveButtonVisible(false);
                return;
            }

            if (_earlyStartActive)
            {
                OnEarlyStartClick();
            }
            SetStartWaveButtonVisible(false);

        }
        public void OnEarlyStartClick()
        {

            
            if (!_earlyStartActive) return;

            if (_earlyStartCoroutine != null)
                StopCoroutine(_earlyStartCoroutine);

            int bonus = CalculateEarlyBonus();
            _earlyStartActive = false;
            SetStartWaveButtonVisible(false);

            if (bonus > 0)
            {
                cur_coins += bonus;
                UpdateStats();
                ShowBonusPopup(bonus); 
            }

            TriggerNextWave(earlyBonus: bonus);
        }

        // ── Hilfsmethoden ─────────────────────────────────────────
        private void StartGame()
        {
            if (_waveIndex > 0 || _allWavesSpawned)
                return;

            clickToStartGameObject?.SetActive(false);

            // Nacht beginnt mit der ersten Welle
            SetNight();

            waveManager.gameObject.SetActive(true);

            waveManager.GetComponent<WaveManager>()?.OnGameStarted();

            SetStartWaveButtonVisible(false);
            
            _levelStartTime = Time.time;
            _enemiesKilled = 0;
            _levelFinished = false;
            
            TriggerNextWave(0);

            Debug.Log("Game gestartet – erste Welle gestartet.");
        }
        private int CalculateEarlyBonus()
        {
            var waveManagerComponent = waveManager.GetComponent<WaveManager>();
            
            int bonus = Mathf.RoundToInt(_earlyStartTimer * waveManagerComponent.waveConfig.goldPerSecondEarlyStart);
            return Mathf.Clamp(bonus, 0, maxEarlyBonus);
        }

        private void UpdateEarlyBonusDisplay()
        {
            if (txt_earlyBonus == null) return;
            int bonus = CalculateEarlyBonus();
            txt_earlyBonus.text = bonus > 0 ? $"+ {bonus} Gold" : "";
        }

        private void SetStartWaveButtonVisible(bool visible)
        {
            if (btn_startWave != null)
                btn_startWave.gameObject.SetActive(visible);
            if (txt_earlyBonus != null)
                txt_earlyBonus.gameObject.SetActive(visible);
            if (_waitingForPlayerStart)
                txt_earlyBonus.text = "Let the sun set";
            
        }

        /// <summary>
        /// Signalisiert dem WaveManager die nächste Welle zu starten.
        /// Passe dies an deine WaveManager-API an.
        /// </summary>
        private void TriggerNextWave(int earlyBonus)
        {
            SetNight();

            isDay = false;
            Debug.Log($"Nächste Welle gestartet. Frühstart-Bonus: {earlyBonus} Gold.");
            var waveManagerComponent = waveManager.GetComponent<WaveManager>();
            waveManagerComponent.AllowNextWave();        
        }
        private void SetNight()
        {
            if (dayScene != null)
                dayScene.SetActive(false);

            if (nightScene != null)
                nightScene.SetActive(true);

            StartCoroutine(TransitionLight(nightColor, nightIntensity));
        }

        private void HealAllTowersAtDay()
        {
            // Aktive Türme heilen.
            foreach (Tower tower in Tower.Active)
            {
                if (tower != null)
                    tower.HealAtNight();
            }

            // Intakte Mauern heilen.
            WallGroup[] wallGroups = FindObjectsByType<WallGroup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            foreach (WallGroup wallGroup in wallGroups)
            {
                if (wallGroup != null)
                    wallGroup.HealAtNight();
            }
        }
        private void SetDay()
        {
            if (dayScene != null)
                dayScene.SetActive(true);

            if (nightScene != null)
                nightScene.SetActive(false);

            StartCoroutine(TransitionLight(dayColor, 1f));
        }
        private IEnumerator TransitionLight(Color targetColor, float targetIntensity)
        {
            if (sceneLight == null)
                yield break;

            Color startColor = sceneLight.color;
            float startIntensity = sceneLight.intensity;

            float elapsed = 0f;

            while (elapsed < dayNightTransitionDuration)
            {
                elapsed += Time.deltaTime;

                float t = Mathf.Clamp01(elapsed / dayNightTransitionDuration);

                // Smooth transition
                t = Mathf.SmoothStep(0f, 1f, t);

                sceneLight.color = Color.Lerp(startColor, targetColor, t);
                sceneLight.intensity = Mathf.Lerp(startIntensity, targetIntensity, t);

                yield return null;
            }

            sceneLight.color = targetColor;
            sceneLight.intensity = targetIntensity;
        }
        private void ShowBonusPopup(int bonus)
        {

        }
        
        private void LvlCompleted()
        {
            if (!_allWavesSpawned) return;
            FinishLevel();
            FindAnyObjectByType<LevelUnlocker>().CompleteLevel();
 
            // Fallback, falls FinishLevel abgebrochen hat (z. B. Level direkt im Editor gestartet, ohne Loadout)
            if (!GameOver)
                ShowVictory(GetScoreBreakdown(), 0);
        }

        private LevelLoadout loadout;
        
        public struct ScoreBreakdown
        {
            public int kills, killScore;
            public int waves, waveScore;
            public int gold, goldScore;
            public int timeSeconds, timeBonus;
            public int baseScore;
            public float multiplier;
            public int total;
        }
 
        /// <summary>Live-Aufschlüsselung für das Pausemenü (gleiche Formel wie CalculateLevelScore).</summary>
        public ScoreBreakdown GetScoreBreakdown()
        {
            var b = new ScoreBreakdown();
 
            b.kills = _enemiesKilled;
            b.killScore = b.kills * 10;
 
            b.waves = _waveIndex;
            b.waveScore = b.waves * 100;
 
            b.gold = cur_coins;
            b.goldScore = b.gold * 2;
 
            b.timeSeconds = _waveIndex > 0 || _levelStartTime > 0f
                ? Mathf.Max(0, Mathf.RoundToInt(Time.time - _levelStartTime))
                : 0;
            b.timeBonus = Mathf.Max(0, 1000 - b.timeSeconds * 2);
 
            b.baseScore = b.killScore + b.waveScore + b.goldScore + b.timeBonus;
 
            var current = LevelLoadoutManager.Instance != null
                ? LevelLoadoutManager.Instance.CurrentLoadout
                : null;
 
            b.multiplier = 1f;
            if (current != null)
            {
                foreach (var perk in current.perks)
                    if (perk != null) b.multiplier *= perk.ScoreMultiplier;
                foreach (var mutator in current.mutators)
                    if (mutator != null) b.multiplier *= mutator.ScoreMultiplier;
            }
 
            b.total = (int)Mathf.Max(0, b.baseScore * b.multiplier);
            return b;
        }
        
        public void FinishLevel()
        {
            if (_levelFinished)
                return;

            _levelFinished = true;

            LevelLoadoutManager loadoutManager = LevelLoadoutManager.Instance;

            if (loadoutManager == null)
            {
                Debug.LogError(
                    "LevelLoadoutManager wurde nicht gefunden. " +
                    "Das Level kann nicht abgeschlossen werden.");

                return;
            }

            loadout = loadoutManager.CurrentLoadout;

            if (loadout == null)
            {
                Debug.LogError("Kein aktuelles LevelLoadout vorhanden.");
                return;
            }

            int completionTime = Mathf.Max(0, Mathf.RoundToInt(Time.time - _levelStartTime));
            int score = CalculateLevelScore(completionTime);
            
            ScoreBreakdown breakdown = GetScoreBreakdown();

            LevelResult result = new LevelResult
            {
                levelIndex = loadout.levelIndex,
                victory = true,
                score = score,
                completionTime = completionTime,
                remainingHealth = cur_health,
                enemiesKilled = _enemiesKilled,
                wavesCompleted = _waveIndex,
                coinsEarned = cur_coins - start_coins <=0?0:cur_coins-start_coins,
                scoreMultiplier = breakdown.multiplier

            };

            LevelDefinition levelDefinition = loadout.levelDefinition;

            if (levelDefinition == null)
            {
                Debug.LogError("Keine LevelDefinition im aktuellen Loadout gefunden.");
                return;
            }
            int previousHighscore = LevelProgressManager.Instance.GetHighscore(result.levelIndex);
            
            LevelProgressManager.Instance.CompleteLevel(
                result,
                levelDefinition);

            Debug.Log(
                $"Level {result.levelIndex} abgeschlossen!\n" +
                $"Score: {result.score}\n" +
                $"Base Score: {CalculateLevelScore((int)result.completionTime)}\n" +
                $"Score Multiplier: x{result.scoreMultiplier:F2}\n" +
                $"Time: {result.completionTime}s\n" +
                $"Waves: {result.wavesCompleted}\n" +
                $"Coins earned: {result.coinsEarned}\n" +
                $"Health: {result.remainingHealth}\n" +
                $"Kills: {result.enemiesKilled}"
            );

            Debug.Log(BuildScoreMultiplierDebug());
            ResearchReward reward = LevelProgressManager.Instance.CompleteLevel(result, levelDefinition);

            ShowVictory(breakdown, previousHighscore, reward);
        }
        private void ShowVictory(ScoreBreakdown breakdown, int previousHighscore, ResearchReward reward = default)
        {
            GameOver = true;

            VictoryScreenUI ui = endScreen != null ? endScreen.GetComponent<VictoryScreenUI>() : null;

            if (ui != null)
                ui.Show(breakdown, previousHighscore, reward);
            else if (endScreen != null)
                endScreen.SetActive(true);
        }
        
        
        private int CalculateLevelScore(int completionTime)
        {
            int score = 0;

            // Gegner
            score += _enemiesKilled * 10;

            // Überlebte Wellen
            score += _waveIndex * 100;

            // Verbleibendes Gold
            score += cur_coins * 2;

            // Zeitbonus
            int timeBonus = Mathf.Max(0, 1000 - completionTime * 2);

            score += timeBonus;
            
            float mutatorMultiplier = CalculateScoreMultiplier();

            return (int)Mathf.Max(0, score * mutatorMultiplier);
        }
        private float CalculateScoreMultiplier()
        {
            float multiplier = 1f;
            
            // Perks
            foreach (PerkDefinition perk in loadout.perks)
            {
                if (perk == null)
                    continue;

                multiplier *= perk.ScoreMultiplier;
            }

            // Mutatoren
            foreach (MutatorDefinition mutator in loadout.mutators)
            {
                if (mutator == null)
                    continue;

                multiplier *= mutator.ScoreMultiplier;
            }
            return multiplier;
        }
        
        private string BuildScoreMultiplierDebug()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            sb.AppendLine("========== SCORE MULTIPLIER ==========");

            float totalMultiplier = 1f;

            sb.AppendLine("Perks:");

            if (loadout.perks == null || loadout.perks.Count == 0)
            {
                sb.AppendLine("  Keine");
            }
            else
            {
                foreach (PerkDefinition perk in loadout.perks)
                {
                    if (perk == null)
                        continue;

                    float multiplier = perk.ScoreMultiplier;
                    totalMultiplier *= multiplier;

                    sb.AppendLine(
                        $"  {perk.name,-30} x{multiplier:F2}"
                    );
                }
            }

            sb.AppendLine();

            sb.AppendLine("Mutatoren:");

            if (loadout.mutators == null || loadout.mutators.Count == 0)
            {
                sb.AppendLine("  Keine");
            }
            else
            {
                foreach (MutatorDefinition mutator in loadout.mutators)
                {
                    if (mutator == null)
                        continue;

                    float multiplier = mutator.ScoreMultiplier;
                    totalMultiplier *= multiplier;

                    sb.AppendLine(
                        $"  {mutator.name,-30} x{multiplier:F2}"
                    );
                }
            }

            sb.AppendLine();
            sb.AppendLine($"Gesamt-Multiplikator: x{totalMultiplier:F2}");
            sb.AppendLine("======================================");

            return sb.ToString();
        }
        public Boolean CanPurchase(int price)  => (cur_coins - price) >= 0;

        public Boolean DoPurchase(int price)
        {
            if (!CanPurchase(price)) return false;
            cur_coins -= price;
            UpdateStats();
            return true;
        }

        private void UpdateStats()
        {
            if (txt_money  != null) txt_money.text  = cur_coins.ToString();
            else Debug.LogWarning("txt_money ist zerstört oder nicht zugewiesen!");

            if (txt_health != null) txt_health.text = cur_health.ToString();
            else Debug.LogWarning("txt_health ist zerstört oder nicht zugewiesen!");
        }

        public void Button_DoubleTime()
        {
            doubleTime = !doubleTime;
            btn_image_fastForward.GetComponent<Image>().sprite =
                doubleTime ? img_doubleTime : img_normspeed;
            Time.timeScale = doubleTime ? 3 : 1;
        }

        public void Pause()
        {
            btn_image_pause.GetComponent<Image>().sprite = img_pause;
            pauseCanvas.gameObject.SetActive(true);
            Time.timeScale = 0;
        }

        public void UnPause()
        {
            pauseCanvas.gameObject.SetActive(false);
            Time.timeScale = doubleTime ? 3 : 1;
            btn_image_pause.GetComponent<Image>().sprite = img_play;
        }


        public void LoseHealth(GameObject enemyOrHero)
        {
            var enemy = enemyOrHero.GetComponent<Enemy>();
            var damage = enemy != null ? enemy.currentHealth : 1;

            cur_health -= damage;

            if (cur_health <= 0)
                ShowDeathScreen();

            UpdateStats();

            if (GameSettings.ScreenShake)
                CameraZoom.Instance.ShakeCamera(0.3f, 0.25f);
        }

        public void GainCoins(GameObject enemy)
        {
            _enemiesKilled++;
            cur_coins += enemy.GetComponent<Enemy>().enemyConfig.goldReward;
            UpdateStats();
        }
        public void SoldObjectReturnCoins(int coins)
        {
            cur_coins += coins;
            UpdateStats();
        }

        

        public void ShowDeathScreen()
        {
            if (GameOver) return;      // LoseHealth kann mehrfach feuern
            GameOver = true;
 
            PauseMenuUI menu = pauseCanvas != null ? pauseCanvas.GetComponent<PauseMenuUI>() : null;
            if (menu != null)
                menu.SetMode(PauseMenuUI.Mode.Died);
 
            pauseCanvas.SetActive(true);
            Time.timeScale = 0;
        }
        

    }
}