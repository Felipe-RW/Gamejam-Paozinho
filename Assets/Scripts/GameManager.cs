using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum GamePhase { Setup, Dealing, BossRoll, PlayerTurn, Resolving, BossTurn, RelicReward, Won, Lost }

public class GameManager : MonoBehaviour
{
    [Header("Chefe")]
    public List<BossData> bosses = new();
    public int healthPerLap = 10;
    public int armorPerLap = 2;
    public float bossTransitionSeconds = 1.5f;
    public float bossRollSeconds = 2f;
    public float dealSeconds = 0.25f;
    public float bossBulletSeconds = 0.8f;
    public float bossHitPause = 0.6f;
    [Tooltip("Espera depois de chegar no novo local (onda/chefe) antes da rodada, enquanto a tela clareia.")]
    public float stageArrivalSeconds = 1.2f;

    [Header("Ondas de inimigos (antes de cada chefe)")]
    [Tooltip("Tipos de inimigo sorteados nas ondas. Vazio = sem ondas, vai direto ao chefe.")]
    public List<BossData> enemyTypes = new();
    [Tooltip("Quantidade de inimigos em cada onda, em ordem. Depois da ultima onda vem o chefe.")]
    public List<int> waveSizes = new() { 2, 3 };
    [Tooltip("Inimigos a mais por onda a cada volta completa pelos chefes.")]
    public int extraEnemiesPerLap = 1;
    public int maxEnemiesPerWave = 5;
    public int enemyHealthPerLap = 5;
    public int enemyArmorPerLap = 1;
    [Tooltip("Desligado = os inimigos entram na ordem da lista Enemy Types (usado pelo teaser).")]
    public bool randomWaveEnemies = true;

    // Ganchos opcionais (usados pelo teaser). Nulos = comportamento normal do jogo.
    // healthOverride: vida fixa para o inimigo/chefe (<= 0 ignora). attackOverride: ataque fixo da rodada (null ignora).
    public Func<BossData, int> healthOverride;
    public Func<EnemyState, BossAttack> attackOverride;

    [Serializable]
    public class StageLocation
    {
        public Sprite image;
        [Tooltip("Nome mostrado na transicao. Vazio = nome do arquivo (sem numero inicial, '_' vira espaco).")]
        public string name;
    }

    [Header("Fundos dos locais (vazio = mantem o fundo da cena)")]
    [Tooltip("Uma por onda, em ordem: com 2 ondas por chefe, 0 e 1 vem antes do 1o chefe, 2 e 3 antes do 2o... Recomeca ao acabar a lista.")]
    public List<StageLocation> waveBackgrounds = new();
    [Tooltip("Um por chefe, na mesma ordem da lista Bosses. Recomeca ao acabar a lista.")]
    public List<StageLocation> bossBackgrounds = new();

    // Local da fase atual (null = sem fundo configurado para ela).
    public StageLocation CurrentLocation
    {
        get
        {
            if (IsBossStage)
                return bossBackgrounds.Count > 0 ? bossBackgrounds[BossIndex % bossBackgrounds.Count] : null;
            if (waveBackgrounds.Count == 0) return null;
            int stage = BossIndex * Mathf.Max(1, WaveCount) + WaveIndex;
            return waveBackgrounds[stage % waveBackgrounds.Count];
        }
    }

    [Header("Jogadores caidos")]
    [Tooltip("Vida com que o jogador caido volta na proxima onda/chefe (1 = vida cheia, 0.5 = metade).")]
    [Range(0.05f, 1f)] public float reviveHealthFraction = 1f;
    [Tooltip("Pausa para o efeito de volta antes da nova rodada.")]
    public float reviveSeconds = 0.8f;

    [Header("Fim da demo")]
    [Tooltip("Ligado = depois do ultimo chefe da lista mostra o painel final e volta ao menu. Desligado = recomeca os chefes mais fortes.")]
    public bool endAfterLastBoss = true;
    public Sprite studioLogo;
    public string endTitle = "Obrigado por jogar!";
    public string endSubtitle = "Em breve na Steam.";
    [Tooltip("Volta ao menu sozinho depois desse tempo (0 = so pelo botao).")]
    public float endAutoReturnSeconds = 12f;

#if UNITY_EDITOR
    // Preenche o logo automaticamente no editor (salve a cena para ele ir para o build).
    void OnValidate()
    {
        if (studioLogo == null)
            studioLogo = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Logo-Studio.jpeg");
    }
#endif

    [Header("Menu")]
    public GameObject menuPanel;
    public GameObject defeatPanel;
    public string menuScene = "Menu";

    [Header("Turno simultaneo")]
    [Tooltip("Tempo em segundos para todos os jogadores realizarem suas jogadas simultaneamente (<= 0 = sem limite).")]
    public float turnTimerSeconds = 30f;

    [Header("Regras")]
    public int suitBonus = 2;
    public int slotsPerPlayer = 3;
    [Tooltip("Ordem em que os naipes agem no fim da rodada. Paus primeiro: o escudo ja existe quando os espinhos revidam as Espadas; Copas depois: a cura recupera o dano dos espinhos.")]
    public Suit[] resolveOrder = { Suit.Clubs, Suit.Spades, Suit.Hearts, Suit.Diamonds };
    [Tooltip("Pausa entre cada carta resolvida, para dar para ler a ordem (0 = sem pausa).")]
    public float resolveStepSeconds = 0.15f;

    [Header("Cartas")]
    public List<CardData> allCards = new();

    [Header("Reliquias")]
    [Tooltip("Catalogo de reliquias disponiveis. Se vazio, carrega de Resources/Relics ou usa as reliquias padrao.")]
    public List<RelicData> allRelics = new();
    public float commonRelicWeight = 50f;
    public float intermediateRelicWeight = 35f;
    public float runicRelicWeight = 15f;
    [HideInInspector] public bool skipRelicReward;

    public GamePhase Phase { get; private set; } = GamePhase.Setup;

    // Sorteios das regras (os efeitos visuais usam UnityEngine.Random e nao podem interferir).
    // No online todos usam a mesma semente, por isso todos veem as mesmas cartas.
    public System.Random Rng { get; set; } = new();
    public NetBattle Net { get; set; } // nulo = partida local
    // Muda a cada turno e a cada escolha de reliquia; identifica a que momento uma jogada pertence.
    public int InputEpoch { get; private set; }
    bool relicClosed;
    bool MustSend => Net != null && !Net.Applying;
    public int BossIndex { get; private set; }
    public int Lap { get; private set; }
    // 0..waveSizes.Count-1 = ondas; waveSizes.Count = chefe.
    public int WaveIndex { get; private set; }
    public int WaveCount => waveSizes.Count;
    public bool IsBossStage => WaveIndex >= waveSizes.Count;
    public BossData Boss => bosses[BossIndex];
    public EnemyState BossEnemy => IsBossStage && enemies.Count > 0 ? enemies[0] : null;
    public IReadOnlyList<EnemyState> Enemies => enemies;
    public int AliveEnemyCount => enemies.Count(e => e.IsAlive);
    // Inimigo atacando agora (durante o turno dos inimigos).
    public EnemyState AttackingEnemy { get; private set; }
    public IReadOnlyList<PlayerState> Players => players;
    public PlayerState CurrentPlayer => players.Count > 0 ? players[FirstUnreadyAliveIndex()] : null;
    public int CardsPlayedThisTurn { get; private set; }
    public float TurnTimeRemaining { get; private set; }
    public bool HasTurnTimer => turnTimerSeconds > 0f && !pauseTurnTimer;
    [HideInInspector] public bool pauseTurnTimer;

    public bool IsPlayerReady(int playerIndex) =>
        playerIndex >= 0 && playerIndex < players.Count && (!players[playerIndex].IsAlive || playerReady[playerIndex]);

    public bool IsPlayerReady(PlayerState player)
    {
        for (int i = 0; i < players.Count; i++)
            if (players[i] == player) return IsPlayerReady(i);
        return false;
    }

    public int ReadyAliveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < players.Count; i++)
                if (players[i].IsAlive && playerReady[i]) count++;
            return count;
        }
    }

    public int AlivePlayerCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < players.Count; i++)
                if (players[i].IsAlive) count++;
            return count;
        }
    }

    public event Action OnStateChanged;
    public event Action<PlayerState, CardData, int> OnCardPlaced;
    public event Action<PlayerState, Suit, int> OnEffectApplied;
    public event Action<PlayerState, CardData> OnCardDealStart;
    // (jogador, dano que passou, dano absorvido pelo bloqueio)
    public event Action<PlayerState, int, int> OnPlayerDamaged;
    public event Action<GamePhase> OnPhaseChanged;
    // (jogador, vida com que voltou)
    public event Action<PlayerState, int> OnPlayerRevived;

    public event Action OnEnemyMovesChosen;
    public event Action OnStageCleared;
    public event Action OnStageSpawned;
    public event Action<EnemyState, BossAttack> OnEnemyAttackStart;
    public event Action OnEnemyAttackEnd;
    public event Action<EnemyState> OnEnemyDefense;
    public event Action<EnemyState, int, int> OnEnemyHit;
    public event Action<EnemyState> OnEnemyDefeated;
    public event Action<EnemyState> OnEnemyParalyzed;
    public event Action<EnemyState> OnEnemyParalyzedSkipped;
    public event Action<EnemyState, int> OnEnemyBlockStripped;

    public event Action<IReadOnlyList<RelicData>> OnRelicRewardStarted;
    public event Action<int, RelicData> OnRelicSelected;
    public event Action<PlayerState, RelicData> OnRelicTriggered;

    readonly List<PlayerState> players = new();
    readonly List<EnemyState> enemies = new();
    readonly List<bool> playerReady = new();
    readonly List<RelicData> currentRelicChoices = new();
    readonly List<RelicData> selectedRelics = new();

    public IReadOnlyList<RelicData> CurrentRelicChoices => currentRelicChoices;
    public RelicData SelectedRelicFor(int playerIndex) =>
        playerIndex >= 0 && playerIndex < selectedRelics.Count ? selectedRelics[playerIndex] : null;
    public bool HasSelectedRelic(int playerIndex) => SelectedRelicFor(playerIndex) != null;

    public void StartGame(List<ClassData> chosenClasses)
    {
        if (chosenClasses.Count < 1 || chosenClasses.Count > 4)
        {
            Debug.LogError("O jogo precisa de 1 a 4 jogadores.");
            return;
        }

        if (bosses.Count == 0)
        {
            Debug.LogError("Adicione pelo menos um chefe na lista Bosses do GameManager.");
            return;
        }

        if (enemyTypes.Count == 0)
            Debug.LogWarning("Lista Enemy Types do GameManager vazia: as ondas serao puladas. Use Game > Generate Enemies.");

        EnsureRelicsLoaded();

        players.Clear();
        playerReady.Clear();
        currentRelicChoices.Clear();
        selectedRelics.Clear();
        int handLimit = HandLimitFor(chosenClasses.Count);
        foreach (var c in chosenClasses)
        {
            players.Add(new PlayerState(c, slotsPerPlayer, handLimit, new Deck(allCards, Rng, c.suit, c.classSuitChance)));
            playerReady.Add(false);
        }

        BossIndex = 0;
        Lap = 0;
        WaveIndex = 0;
        SpawnStage();

        StopAllCoroutines();
        StartCoroutine(StartRoutine());
    }

    public static int HandLimitFor(int playerCount) => 9 - playerCount;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) ToggleMenu();

        bool paused = Net == null && menuPanel != null && menuPanel.activeSelf;
        if (Phase == GamePhase.PlayerTurn && HasTurnTimer && !paused)
        {
            TurnTimeRemaining = Mathf.Max(0f, TurnTimeRemaining - Time.deltaTime);
            if (TurnTimeRemaining <= 0f)
                ForceEndAllTurns();
        }
    }

    public void ToggleMenu()
    {
        if (menuPanel != null) menuPanel.SetActive(!menuPanel.activeSelf);
    }

    public void BackToMenu()
    {
        SceneManager.LoadScene(menuScene);
    }

    void SetPhase(GamePhase phase)
    {
        Phase = phase;
        if (defeatPanel != null) defeatPanel.SetActive(phase == GamePhase.Lost);
        OnPhaseChanged?.Invoke(phase);
        OnStateChanged?.Invoke();
    }

    int HealthFor(BossData data)
    {
        var table = data.healthByPlayerCount;
        if (table == null || table.Length == 0) return 1;
        return table[Mathf.Clamp(players.Count - 1, 0, table.Length - 1)];
    }

    int WaveSize(int wave) =>
        Mathf.Clamp(waveSizes[wave] + Lap * extraEnemiesPerLap, 0, Mathf.Max(1, maxEnemiesPerWave));

    void SpawnStage()
    {
        // Pula ondas vazias ou sem tipos de inimigo configurados.
        while (!IsBossStage && (enemyTypes.Count == 0 || WaveSize(WaveIndex) <= 0))
            WaveIndex++;

        enemies.Clear();
        AttackingEnemy = null;

        if (IsBossStage)
        {
            var boss = Boss;
            enemies.Add(new EnemyState(boss, true,
                OverrideHealth(boss, HealthFor(boss) + Lap * healthPerLap),
                boss.startingArmor + Lap * armorPerLap));
            return;
        }

        int count = WaveSize(WaveIndex);
        for (int i = 0; i < count; i++)
        {
            var data = randomWaveEnemies
                ? enemyTypes[Rng.Next(enemyTypes.Count)]
                : enemyTypes[i % enemyTypes.Count];
            enemies.Add(new EnemyState(data, false,
                OverrideHealth(data, HealthFor(data) + Lap * enemyHealthPerLap),
                data.startingArmor + Lap * enemyArmorPerLap));
        }
    }

    int OverrideHealth(BossData data, int health)
    {
        if (healthOverride == null) return health;
        int forced = healthOverride(data);
        return forced > 0 ? forced : health;
    }

    // Encerra a fase atual como se todos os inimigos tivessem caido (corte de cena do teaser).
    // So funciona na vez de um jogador, quando nenhuma rotina do jogo esta rodando.
    public void ForceClearStage()
    {
        if (Phase != GamePhase.PlayerTurn) return;
        foreach (var e in enemies) e.health = 0;
        StartCoroutine(NextStageRoutine());
    }

    IEnumerator NextStageRoutine()
    {
        bool clearedBoss = IsBossStage;
        SetPhase(GamePhase.BossTurn);
        OnStageCleared?.Invoke();
        yield return new WaitForSeconds(bossTransitionSeconds);

        // Ultimo chefe derrotado: fim da demo (sem recomecar a lista de chefes).
        if (clearedBoss && endAfterLastBoss && BossIndex >= bosses.Count - 1)
        {
            SetPhase(GamePhase.Won);
            EndScreen.Show(this, studioLogo, endTitle, endSubtitle, endAutoReturnSeconds);
            yield break;
        }

        if (clearedBoss && !skipRelicReward)
            yield return RelicRewardRoutine();

        if (IsBossStage)
        {
            WaveIndex = 0;
            BossIndex++;
            if (BossIndex >= bosses.Count)
            {
                BossIndex = 0;
                Lap++;
            }
        }
        else
        {
            WaveIndex++;
        }

        SpawnStage();
        foreach (var p in players) p.block = 0;
        OnStageSpawned?.Invoke();
        if (stageArrivalSeconds > 0f) yield return new WaitForSeconds(stageArrivalSeconds); // tela clareando no novo local

        // Quem caiu na fase anterior volta para a nova onda/chefe, mantendo a mao.
        if (RevivePlayers()) yield return new WaitForSeconds(reviveSeconds);
        yield return EnsureHands(); // quem voltou sem cartas recebe uma mao nova

        StartCoroutine(BeginRound());
    }

    // ---------- Reliquias ----------

    public void EnsureRelicsLoaded()
    {
        allRelics.RemoveAll(r => r == null);
        if (allRelics.Count > 0) return;

        var loaded = Resources.LoadAll<RelicData>("Relics");
        if (loaded != null && loaded.Length > 0)
        {
            // Mesma ordem em todos os computadores (LoadAll nao garante), senao o sorteio diverge.
            Array.Sort(loaded, (a, b) => string.CompareOrdinal(a.name, b.name));
            allRelics.AddRange(loaded);
            return;
        }

        foreach (RelicEffect effect in Enum.GetValues(typeof(RelicEffect)))
            allRelics.Add(RelicData.CreateDefault(effect));
    }

    float WeightFor(RelicRarity rarity) => rarity switch
    {
        RelicRarity.Common => Mathf.Max(0f, commonRelicWeight),
        RelicRarity.Intermediate => Mathf.Max(0f, intermediateRelicWeight),
        RelicRarity.Runic => Mathf.Max(0f, runicRelicWeight),
        _ => 1f
    };

    // Sorteia ate "count" reliquias distintas respeitando os pesos por raridade (usado no pos-chefe e na futura loja).
    public List<RelicData> RollRelicChoices(int count = 3, Predicate<RelicData> filter = null)
    {
        EnsureRelicsLoaded();
        var pool = new List<RelicData>();
        foreach (var r in allRelics)
            if (r != null && (filter == null || filter(r))) pool.Add(r);

        var result = new List<RelicData>();
        for (int pick = 0; pick < count && pool.Count > 0; pick++)
        {
            RelicData chosen = PickWeightedRelic(pool);
            if (chosen == null) break;
            result.Add(chosen);
            pool.Remove(chosen);
        }
        return result;
    }

    RelicData PickWeightedRelic(List<RelicData> pool)
    {
        if (pool.Count == 0) return null;

        float totalWeight = 0f;
        foreach (RelicRarity rarity in Enum.GetValues(typeof(RelicRarity)))
            if (pool.Exists(r => r.rarity == rarity))
                totalWeight += WeightFor(rarity);

        if (totalWeight <= 0f)
            return pool[Rng.Next(pool.Count)];

        float roll = (float)Rng.NextDouble() * totalWeight;
        float acc = 0f;
        RelicRarity pickedRarity = pool[0].rarity;
        foreach (RelicRarity rarity in Enum.GetValues(typeof(RelicRarity)))
        {
            if (!pool.Exists(r => r.rarity == rarity)) continue;
            acc += WeightFor(rarity);
            if (roll <= acc) { pickedRarity = rarity; break; }
        }

        var bucket = pool.FindAll(r => r.rarity == pickedRarity);
        return bucket[Rng.Next(bucket.Count)];
    }

    IEnumerator RelicRewardRoutine()
    {
        var choices = RollRelicChoices(3);
        if (choices.Count == 0) yield break;

        currentRelicChoices.Clear();
        currentRelicChoices.AddRange(choices);
        selectedRelics.Clear();
        for (int i = 0; i < players.Count; i++) selectedRelics.Add(null);

        relicClosed = false;
        InputEpoch++;
        SetPhase(GamePhase.RelicReward);
        OnRelicRewardStarted?.Invoke(currentRelicChoices);

        while (!AllPlayersSelectedRelic())
            yield return null;

        yield return new WaitForSeconds(0.45f);

        for (int i = 0; i < players.Count; i++)
            if (selectedRelics[i] != null) players[i].AddRelic(selectedRelics[i]);

        currentRelicChoices.Clear();
        selectedRelics.Clear();
        OnStateChanged?.Invoke();
    }

    public void SelectRelic(int playerIndex, int choiceIndex)
    {
        if (choiceIndex < 0 || choiceIndex >= currentRelicChoices.Count) return;
        SelectRelic(playerIndex, currentRelicChoices[choiceIndex]);
    }

    public void SelectRelic(int playerIndex, RelicData relic)
    {
        if (Phase != GamePhase.RelicReward || relicClosed) return;
        if (playerIndex < 0 || playerIndex >= selectedRelics.Count) return;
        if (relic != null && !currentRelicChoices.Contains(relic)) return;
        if (MustSend) { Net.Send(NetBattle.Kind.Relic, playerIndex, currentRelicChoices.IndexOf(relic)); return; }

        selectedRelics[playerIndex] = relic;
        // Fecha na hora: um cancelamento atrasado nao pode reabrir so em alguns computadores.
        relicClosed = AllPlayersSelectedRelic();
        OnRelicSelected?.Invoke(playerIndex, relic);
        OnStateChanged?.Invoke();
    }

    bool AllPlayersSelectedRelic()
    {
        if (selectedRelics.Count == 0) return true;
        for (int i = 0; i < selectedRelics.Count; i++)
            if (selectedRelics[i] == null) return false;
        return true;
    }

    bool RevivePlayers()
    {
        bool any = false;
        foreach (var p in players)
        {
            if (p.IsAlive) continue;
            int amount = Mathf.Max(1, Mathf.CeilToInt(p.classData.maxHealth * reviveHealthFraction));
            p.health = Mathf.Min(p.classData.maxHealth, amount);
            p.block = 0;
            any = true;
            OnPlayerRevived?.Invoke(p, p.health);
        }
        if (any) OnStateChanged?.Invoke();
        return any;
    }

    IEnumerator EnsureHands()
    {
        bool any = false;
        foreach (var p in players)
        {
            if (!p.IsAlive || p.hand.Cards.Count > 0) continue;

            if (!any)
            {
                any = true;
                SetPhase(GamePhase.Dealing);
            }

            var gold = p.deck.TakeMatching(c => c.suit == Suit.Diamonds && c.value > 4);
            if (gold == null)
            {
                var options = allCards.FindAll(c => c.suit == Suit.Diamonds && c.value > 4);
                if (options.Count > 0) gold = options[Rng.Next(options.Count)];
            }
            if (gold != null) yield return DealCard(p, gold);

            for (int i = 0; i < 2; i++)
            {
                var card = p.deck.Draw();
                if (card == null) break;
                yield return DealCard(p, card);
            }
        }
    }

    IEnumerator StartRoutine()
    {
        SetPhase(GamePhase.Dealing);
        yield return null;

        foreach (var p in players)
            while (!p.hand.IsFull)
            {
                var card = p.deck.Draw();
                if (card == null) break;
                yield return DealCard(p, card);
            }

        yield return EnsureHands();
        StartCoroutine(BeginRound());
    }

    IEnumerator DealCard(PlayerState player, CardData card)
    {
        OnCardDealStart?.Invoke(player, card);
        yield return new WaitForSeconds(dealSeconds);
        player.hand.Add(card);
        OnStateChanged?.Invoke();
    }

    IEnumerator DrawRoutine(int startIndex, int count)
    {
        while (count > 0)
        {
            bool drewAny = false;
            for (int k = 0; k < players.Count && count > 0; k++)
            {
                var p = players[(startIndex + k) % players.Count];
                if (!p.IsAlive || p.hand.IsFull) continue;

                var card = p.deck.Draw();
                if (card == null) continue;

                yield return DealCard(p, card);
                count--;
                drewAny = true;
            }
            if (!drewAny) yield break;
        }
    }

    IEnumerator BeginRound()
    {
        SetPhase(GamePhase.BossRoll);
        yield return new WaitForSeconds(bossRollSeconds);

        foreach (var e in enemies)
        {
            if (!e.IsAlive) continue;
            var forced = attackOverride?.Invoke(e);
            if (forced != null) e.currentAttack = forced;
            else e.PickAttack(Rng);
            e.block = e.armor;
        }
        OnEnemyMovesChosen?.Invoke();

        BeginTurn();
    }

    void BeginTurn()
    {
        CardsPlayedThisTurn = 0;
        for (int i = 0; i < playerReady.Count; i++) playerReady[i] = false;
        TurnTimeRemaining = Mathf.Max(0f, turnTimerSeconds);
        InputEpoch++;
        if (Net != null) Net.CheckState(StateHash());
        SetPhase(GamePhase.PlayerTurn);
    }

    // Resumo do estado para conferir se os computadores continuam iguais.
    int StateHash()
    {
        unchecked
        {
            int h = 17;
            void Add(int v) => h = h * 31 + v;
            foreach (var p in players)
            {
                Add(p.health); Add(p.block); Add(p.deck.Count);
                foreach (var c in p.hand.Cards) Add(allCards.IndexOf(c));
            }
            foreach (var e in enemies)
            {
                Add(e.health); Add(e.armor); Add(e.currentAttack != null ? e.data.attacks.IndexOf(e.currentAttack) : -1);
            }
            return h;
        }
    }

    // Espadas sempre pedem um inimigo alvo, mesmo com um so (ou o chefe): o jogador escolhe quem atacar.
    public bool NeedsTarget(CardData card) => card != null && card.suit == Suit.Spades && AliveEnemyCount > 0;

    public int FirstAliveEnemy()
    {
        for (int i = 0; i < enemies.Count; i++)
            if (enemies[i].IsAlive) return i;
        return -1;
    }

    // Alvo escolhido se ainda vivo; senao o proximo inimigo vivo da fileira.
    int ResolveEnemyTarget(int index)
    {
        if (enemies.Count == 0) return -1;
        index = Mathf.Clamp(index, 0, enemies.Count - 1);
        for (int k = 0; k < enemies.Count; k++)
        {
            int i = (index + k) % enemies.Count;
            if (enemies[i].IsAlive) return i;
        }
        return -1;
    }

    public bool PlayCard(CardData card, int targetPlayerIndex, int slotIndex = -1, int enemyTarget = -1) =>
        PlayCard(FirstUnreadyAliveIndex(), card, targetPlayerIndex, slotIndex, enemyTarget);

    public bool PlayCard(int playerIndex, CardData card, int targetPlayerIndex, int slotIndex = -1, int enemyTarget = -1)
    {
        if (Phase != GamePhase.PlayerTurn) return false;
        if (playerIndex < 0 || playerIndex >= players.Count) return false;
        if (targetPlayerIndex < 0 || targetPlayerIndex >= players.Count) return false;

        var actor = players[playerIndex];
        if (!actor.IsAlive || IsPlayerReady(playerIndex)) return false;
        if (!actor.hand.Cards.Contains(card)) return false;

        var target = players[targetPlayerIndex];
        if (!target.IsAlive) return false;

        if (card.suit == Suit.Spades)
        {
            bool valid = enemyTarget >= 0 && enemyTarget < enemies.Count && enemies[enemyTarget].IsAlive;
            if (!valid)
            {
                if (NeedsTarget(card)) return false;
                enemyTarget = FirstAliveEnemy();
            }
        }

        if (slotIndex < 0) slotIndex = target.FreeSlotIndex();
        if (slotIndex < 0 || slotIndex >= target.slots.Length || target.slots[slotIndex] != null) return false;

        if (MustSend)
        {
            Net.Send(NetBattle.Kind.Play, playerIndex, allCards.IndexOf(card), targetPlayerIndex, slotIndex, enemyTarget);
            return true;
        }

        actor.hand.Remove(card);
        target.slots[slotIndex] = card;
        target.slotPlayedBy[slotIndex] = playerIndex;
        target.slotTarget[slotIndex] = enemyTarget;
        CardsPlayedThisTurn++;

        OnCardPlaced?.Invoke(target, card, slotIndex);
        OnStateChanged?.Invoke();
        return true;
    }

    public bool ReturnCard(int targetPlayerIndex, int slotIndex)
    {
        if (targetPlayerIndex < 0 || targetPlayerIndex >= players.Count) return false;
        var target = players[targetPlayerIndex];
        if (slotIndex < 0 || slotIndex >= target.slots.Length) return false;
        return ReturnCard(target.slotPlayedBy[slotIndex], targetPlayerIndex, slotIndex);
    }

    public bool ReturnCard(int playerIndex, int targetPlayerIndex, int slotIndex)
    {
        if (Phase != GamePhase.PlayerTurn) return false;
        if (playerIndex < 0 || playerIndex >= players.Count) return false;
        if (targetPlayerIndex < 0 || targetPlayerIndex >= players.Count) return false;

        var actor = players[playerIndex];
        if (!actor.IsAlive || IsPlayerReady(playerIndex)) return false;

        var target = players[targetPlayerIndex];
        if (slotIndex < 0 || slotIndex >= target.slots.Length) return false;

        var card = target.slots[slotIndex];
        if (card == null || target.slotPlayedBy[slotIndex] != playerIndex) return false;
        if (MustSend) { Net.Send(NetBattle.Kind.Return, playerIndex, targetPlayerIndex, slotIndex); return true; }

        target.slots[slotIndex] = null;
        actor.hand.Add(card);
        CardsPlayedThisTurn = Mathf.Max(0, CardsPlayedThisTurn - 1);
        OnStateChanged?.Invoke();
        return true;
    }

    public void SetPlayerReady(int playerIndex, bool ready)
    {
        if (Phase != GamePhase.PlayerTurn) return;
        if (playerIndex < 0 || playerIndex >= players.Count) return;
        if (!players[playerIndex].IsAlive) return;
        if (playerReady[playerIndex] == ready) return;
        if (MustSend) { Net.Send(NetBattle.Kind.Ready, playerIndex, ready ? 1 : 0); return; }

        playerReady[playerIndex] = ready;
        if (AllAlivePlayersReady())
        {
            OnStateChanged?.Invoke();
            StartCoroutine(ResolveRoundRoutine());
        }
        else
        {
            OnStateChanged?.Invoke();
        }
    }

    public void TogglePlayerReady(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerReady.Count) return;
        SetPlayerReady(playerIndex, !playerReady[playerIndex]);
    }

    public void EndTurn(int playerIndex) => SetPlayerReady(playerIndex, true);

    public void EndTurn()
    {
        if (Phase != GamePhase.PlayerTurn) return;
        int next = FirstUnreadyAliveIndex();
        if (next >= 0 && !IsPlayerReady(next)) SetPlayerReady(next, true);
        else ForceEndAllTurns();
    }

    public void ForceEndAllTurns()
    {
        if (Phase != GamePhase.PlayerTurn) return;
        if (MustSend) { Net.SendForceEnd(); return; }
        for (int i = 0; i < players.Count; i++)
            if (players[i].IsAlive) playerReady[i] = true;
        OnStateChanged?.Invoke();
        StartCoroutine(ResolveRoundRoutine());
    }

    bool AllAlivePlayersReady()
    {
        if (players.Count == 0) return false;
        for (int i = 0; i < players.Count; i++)
            if (players[i].IsAlive && !playerReady[i]) return false;
        return true;
    }

    int FirstUnreadyAliveIndex()
    {
        for (int i = 0; i < players.Count; i++)
            if (players[i].IsAlive && !playerReady[i]) return i;
        return NextAliveFromStart();
    }

    // Valor que a carta do slot vai aplicar (valor + bonus de naipe + reliquias).
    public int SlotAmount(PlayerState owner, int slotIndex)
    {
        var card = owner.slots[slotIndex];
        if (card == null) return 0;
        var player = players[owner.slotPlayedBy[slotIndex]];
        int amount = card.value;

        if (card.suit == player.classData.suit)
        {
            amount += suitBonus;
            var fullStrength = player.GetRelic(RelicEffect.FullStrength);
            if (fullStrength != null)
            {
                float frac = fullStrength.threshold > 0f ? fullStrength.threshold : 0.35f;
                if (player.IsAtOrBelowHealthFraction(frac))
                {
                    int bonus = fullStrength.intValue > 0 ? fullStrength.intValue : 2;
                    amount += bonus * player.CountRelics(RelicEffect.FullStrength);
                }
            }
        }

        if (card.suit == Suit.Clubs)
        {
            int adaptiveCount = player.CountRelics(RelicEffect.AdaptiveShield);
            if (adaptiveCount > 0)
            {
                var r = player.GetRelic(RelicEffect.AdaptiveShield);
                amount += adaptiveCount * (r != null && r.intValue > 0 ? r.intValue : 1);
            }
        }

        return amount;
    }

    // Ordem configurada sem repeticoes; naipes que faltarem vao para o fim (nenhuma carta fica sem resolver).
    List<Suit> ResolveOrder()
    {
        var order = new List<Suit>();
        if (resolveOrder != null)
            foreach (var s in resolveOrder) if (!order.Contains(s)) order.Add(s);
        foreach (Suit s in Enum.GetValues(typeof(Suit))) if (!order.Contains(s)) order.Add(s);
        return order;
    }

    IEnumerator ResolveRoundRoutine()
    {
        SetPhase(GamePhase.Resolving);
        foreach (var e in enemies)
            if (e.IsAlive && e.ApplyDefense()) OnEnemyDefense?.Invoke(e);

        // Resolve por naipe, na ordem de resolveOrder; dentro de cada naipe, por jogador e slot.
        foreach (var suit in ResolveOrder())
            for (int o = 0; o < players.Count; o++)
            {
                var owner = players[o];
                for (int i = 0; i < owner.slots.Length; i++)
                {
                    var card = owner.slots[i];
                    if (card == null || card.suit != suit) continue;

                    int playedBy = owner.slotPlayedBy[i];
                    int amount = SlotAmount(owner, i);
                    players[playedBy].deck.Discard(card);
                    owner.slots[i] = null;
                    OnStateChanged?.Invoke();

                    ApplySuitEffect(o, playedBy, card.suit, amount, owner.slotTarget[i]);
                    if (card.suit == Suit.Diamonds)
                    {
                        yield return DrawRoutine(o, amount);
                        var playedByPlayer = players[playedBy];
                        var cycleRelic = playedByPlayer.GetRelic(RelicEffect.CardCycle);
                        if (cycleRelic != null && playedByPlayer.IsAlive)
                        {
                            int needed = cycleRelic.intValue > 0 ? cycleRelic.intValue : 3;
                            playedByPlayer.diamondsPlayedCount++;
                            if (playedByPlayer.diamondsPlayedCount >= needed)
                            {
                                playedByPlayer.diamondsPlayedCount -= needed;
                                yield return CyclePlayerDeckRoutine(playedByPlayer, cycleRelic);
                            }
                            else
                            {
                                OnStateChanged?.Invoke();
                            }
                        }
                    }
                    if (resolveStepSeconds > 0f) yield return new WaitForSeconds(resolveStepSeconds);
                }
            }

        // Espinhos podem derrubar todos durante a resolucao: derrota, mesmo que a fase tenha acabado.
        if (!players.Exists(p => p.IsAlive)) { SetPhase(GamePhase.Lost); yield break; }

        if (AliveEnemyCount == 0)
        {
            StartCoroutine(NextStageRoutine());
            yield break;
        }
        StartCoroutine(EnemiesAttackRoutine());
    }

    void ApplySuitEffect(int ownerIndex, int playedBy, Suit suit, int amount, int enemyTarget)
    {
        var owner = players[ownerIndex];
        switch (suit)
        {
            case Suit.Clubs:
                owner.block += amount;
                break;
            case Suit.Spades:
                int target = ResolveEnemyTarget(enemyTarget);
                if (target >= 0) DamageEnemy(enemies[target], amount, playedBy);
                break;
            case Suit.Hearts:
                owner.Heal(amount);
                break;
        }
        OnEffectApplied?.Invoke(owner, suit, amount);
    }

    IEnumerator CyclePlayerDeckRoutine(PlayerState player, RelicData relic)
    {
        OnRelicTriggered?.Invoke(player, relic);

        for (int k = player.hand.Cards.Count - 1; k >= 0; k--)
        {
            var handCard = player.hand.Cards[k];
            player.hand.Remove(handCard);
            player.deck.Discard(handCard);
        }
        player.deck.RecycleAllAndShuffle();
        OnStateChanged?.Invoke();

        while (!player.hand.IsFull)
        {
            var drawn = player.deck.Draw();
            if (drawn == null) break;
            yield return DealCard(player, drawn);
        }
    }

    void DamageEnemy(EnemyState enemy, int amount, int attackerIndex)
    {
        var attacker = players[attackerIndex];

        // Quebra Escudo: remove 1 ponto de bloqueio do inimigo ao atacar.
        var breaker = attacker.GetRelic(RelicEffect.ShieldBreaker);
        if (breaker != null && enemy.block > 0)
        {
            int strip = Math.Min(enemy.block, (breaker.intValue > 0 ? breaker.intValue : 1) * attacker.CountRelics(RelicEffect.ShieldBreaker));
            enemy.block -= strip;
            OnEnemyBlockStripped?.Invoke(enemy, strip);
            OnRelicTriggered?.Invoke(attacker, breaker);
        }

        int dealt = enemy.TakeDamage(amount, out int absorbed);
        OnEnemyHit?.Invoke(enemy, dealt, absorbed);

        // Ataque Relampago: 25% de chance de deixar o inimigo Paralisado.
        var lightning = attacker.GetRelic(RelicEffect.LightningStrike);
        if (lightning != null && enemy.IsAlive && !enemy.paralyzed)
        {
            float chance = lightning.procChance > 0f ? lightning.procChance : 0.25f;
            if (Rng.NextDouble() < chance)
            {
                enemy.paralyzed = true;
                OnEnemyParalyzed?.Invoke(enemy);
                OnRelicTriggered?.Invoke(attacker, lightning);
            }
        }

        if (enemy.thorns > 0)
        {
            int absorbedThorns = attacker.TakeDamage(enemy.thorns);
            OnPlayerDamaged?.Invoke(attacker, enemy.thorns - absorbedThorns, absorbedThorns);
        }

        if (!enemy.IsAlive) OnEnemyDefeated?.Invoke(enemy);
        OnStateChanged?.Invoke();
    }

    IEnumerator EnemiesAttackRoutine()
    {
        SetPhase(GamePhase.BossTurn);

        bool attacked = false;
        foreach (var enemy in enemies)
        {
            var attack = enemy.currentAttack;
            if (!enemy.IsAlive) continue;

            if (enemy.paralyzed)
            {
                enemy.paralyzed = false;
                OnEnemyParalyzedSkipped?.Invoke(enemy);
                OnStateChanged?.Invoke();
                yield return new WaitForSeconds(bossHitPause);
                continue;
            }

            if (attack == null || attack.damage <= 0) continue;
            if (!players.Exists(p => p.IsAlive)) break;

            attacked = true;
            AttackingEnemy = enemy;
            for (int h = 0; h < attack.hits; h++)
            {
                OnEnemyAttackStart?.Invoke(enemy, attack);
                yield return new WaitForSeconds(bossBulletSeconds);

                foreach (var p in players)
                {
                    if (!p.IsAlive) continue;
                    int absorbed = p.TakeDamage(attack.damage);
                    int dealt = attack.damage - absorbed;
                    OnPlayerDamaged?.Invoke(p, dealt, absorbed);

                    var lastChance = p.GetRelic(RelicEffect.LastChance);
                    if (lastChance != null && dealt > 0)
                    {
                        int hpLimit = lastChance.intValue > 0 ? lastChance.intValue : 5;
                        float chance = lastChance.procChance > 0f ? lastChance.procChance : 0.5f;
                        if (p.health <= hpLimit && Rng.NextDouble() < chance)
                        {
                            p.health = p.classData.maxHealth;
                            OnRelicTriggered?.Invoke(p, lastChance);
                        }
                    }
                }
                OnStateChanged?.Invoke();
                yield return new WaitForSeconds(bossHitPause);
            }
        }
        AttackingEnemy = null;
        if (attacked) OnEnemyAttackEnd?.Invoke();

        foreach (var p in players) p.block = 0;

        if (!players.Exists(p => p.IsAlive)) { SetPhase(GamePhase.Lost); yield break; }

        yield return EnsureHands();
        StartCoroutine(BeginRound());
    }

    int NextAliveFromStart()
    {
        for (int i = 0; i < players.Count; i++)
            if (players[i].IsAlive) return i;
        return 0;
    }
}
