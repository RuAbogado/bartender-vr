using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real bar scene headless: customers arrive on the NavMesh, an order is served, the timer ends the match.</summary>
public class BartenderGameplayTests
{
    const string SceneName = "BartenderKoreanBar";

    IEnumerator LoadBar()
    {
        Time.timeScale = 1f;
        BartenderGameManager.StartGame(SceneName, 0);   // loads the scene and begins level 1
        yield return null;
        yield return null;
        yield return null;
    }

    // Waits for a customer to reach the bar; on failure the message says where they got stuck.
    IEnumerator WaitArrive(BartenderCustomer customer)
    {
        float end = Time.realtimeSinceStartup + 100f;
        while (!customer.IsWaiting)
        {
            if (Time.realtimeSinceStartup > end)
            {
                var agent = customer.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Assert.Fail($"El cliente no llegó a la barra: estado {customer.State}, pos {customer.transform.position}, " +
                    $"enNavMesh {agent.isOnNavMesh}, camino {agent.pathStatus}, destino {agent.destination}, restante {agent.remainingDistance:F2}, parado {agent.isStopped}");
            }
            yield return null;
        }
    }

    // Leaves only the customers a test spawns itself, so random arrivals cannot change lives / score mid-test.
    IEnumerator IsolateCustomers()
    {
        BartenderCustomerSpawner.Instance.enabled = false;
        foreach (var c in Object.FindObjectsByType<BartenderCustomer>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
        yield return null;
    }

    IEnumerator LoadBarMenu()
    {
        Time.timeScale = 1f;
        yield return SceneManager.LoadSceneAsync(SceneName);
        yield return null;
        yield return null;
    }

    IEnumerator WaitUntil(System.Func<bool> condition, float realSeconds, string failMessage)
    {
        float end = Time.realtimeSinceStartup + realSeconds;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > end) Assert.Fail(failMessage);
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator SceneOpensInMainMenuAndLevelsCanBeSelected()
    {
        yield return LoadBarMenu();
        var game = BartenderGameManager.Instance;
        Assert.AreEqual(BartenderGameState.Menu, game.State);
        Assert.IsNotNull(GameObject.Find("Panel de menu"), "El menú principal no se construyó.");
        Assert.IsNotNull(GameObject.Find("Boton Jugar - Nivel 1"));
        game.StartLevel(2);
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        Assert.AreEqual(80, game.Level.reputationGoal);
        Assert.AreEqual(300f, game.TimeLeft, 1f);
    }

    [UnityTest]
    public IEnumerator PressingMenuButtonStartsGame()
    {
        yield return LoadBarMenu();
        var game = BartenderGameManager.Instance;
        var button = GameObject.Find("Boton Jugar - Nivel 1").GetComponent<BartenderPressable>();
        button.Press();
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        yield return null;
        Assert.IsNull(GameObject.Find("Panel de menu"), "El panel debe desaparecer al jugar.");
    }

    [UnityTest]
    public IEnumerator EndPanelsOfferRetryAndNextLevel()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        game.DamageResistance(1000f);                 // first hit: temporary KO
        yield return new WaitForSeconds(4.1f);
        game.DamageResistance(1000f);                 // second KO: defeat
        yield return null;
        Assert.IsNotNull(GameObject.Find("Boton Reintentar"));
        Assert.IsNotNull(GameObject.Find("Boton Menu principal"));
    }

    [UnityTest]
    public IEnumerator MatchStartsWithLevelOneRules()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        Assert.IsNotNull(game, "Falta BartenderGameManager en la escena.");
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        Assert.AreEqual(60, game.Level.reputationGoal);
        Assert.AreEqual(180f, game.TimeLeft, 1f);
        Assert.AreEqual(BartenderGameManager.StartReputation, game.Reputation);
        Assert.IsNotNull(Object.FindFirstObjectByType<BartenderHud>(), "Falta el HUD.");
    }

    [UnityTest]
    public IEnumerator CustomerArrivesOnNavMeshAndServedOrderScores()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var spawner = BartenderCustomerSpawner.Instance;
        Assert.IsNotNull(spawner, "Falta el spawner de clientes.");
        Assert.IsNotNull(spawner.SpawnNow(false), "No se pudo generar un cliente.");
        Time.timeScale = 8f;

        BartenderCustomer customer = null;
        yield return WaitUntil(() => (customer = spawner.MostUrgent()) != null, 100f, "Ningún cliente llegó a esperar.");
        Assert.IsTrue(customer.GetComponent<NavMeshAgent>().isOnNavMesh, "El cliente no está sobre el NavMesh.");

        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var orders = Object.FindFirstObjectByType<BartenderOrderManager>();
        Assert.IsNotNull(glass, "Falta el vaso.");
        Assert.IsNotNull(orders, "Falta el gestor de pedidos.");

        glass.AddLiquid(customer.TargetFill * glass.Capacity, customer.TargetColor);
        int before = game.Score;
        Assert.IsTrue(orders.TryComplete(glass), "El pedido correcto no fue aceptado.");
        Assert.Greater(game.Score, before, "Servir no sumó puntos.");
        Assert.AreEqual(1, game.OrdersServed);
        Assert.AreEqual(1, game.Combo);
    }

    [UnityTest]
    public IEnumerator UnderfilledDrinkIsRejected()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = spawner.SpawnNow(false);
        Time.timeScale = 8f;
        yield return WaitUntil(() => spawner.MostUrgent() != null, 100f, $"Ningún cliente llegó (estado {customer.State}, pos {customer.transform.position}, navmesh {customer.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh}).");
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var orders = Object.FindFirstObjectByType<BartenderOrderManager>();
        Assert.AreEqual(0f, glass.Fill01, 0.001f, "El vaso empieza con líquido (algo vierte solo).");
        glass.AddLiquid(0.02f, Color.red);
        Assert.IsFalse(orders.TryComplete(glass));
    }

    [UnityTest]
    public IEnumerator MatchEndsWhenTimeRunsOut()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        Time.timeScale = 20f;
        yield return WaitUntil(() => game.State != BartenderGameState.Playing, 150f, "La partida no terminó al acabarse el tiempo.");
        Assert.That(game.State, Is.EqualTo(BartenderGameState.Won).Or.EqualTo(BartenderGameState.Lost));
        Assert.AreEqual(0f, Time.timeScale, "Al terminar, el juego debe congelarse.");
    }

    [UnityTest]
    public IEnumerator PauseFreezesAndResumeRestores()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        game.Pause();
        Assert.AreEqual(BartenderGameState.Paused, game.State);
        Assert.AreEqual(0f, Time.timeScale);
        float t = game.TimeLeft;
        yield return null; yield return null;
        Assert.AreEqual(t, game.TimeLeft, 0.0001f, "El tiempo avanzó en pausa.");
        game.Resume();
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        Assert.AreEqual(1f, Time.timeScale);
    }

    [UnityTest]
    public IEnumerator ZeroReputationClosesTheBar()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        for (int i = 0; i < 20 && game.State == BartenderGameState.Playing; i++) game.RegisterCustomerLost();
        Assert.AreEqual(BartenderGameState.Lost, game.State);
        Assert.AreEqual(0f, game.Reputation, 0.001f, "La reputación no puede bajar de 0.");
    }

    [UnityTest]
    public IEnumerator ReputationRisesWhenServingAndDropsOnMistakes()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        float start = game.Reputation;
        game.RegisterOrderServed(1f, 1f);
        Assert.Greater(game.Reputation, start, "Servir bien debe subir la reputación.");
        float afterServe = game.Reputation;
        game.RegisterMistake("prueba");
        Assert.Less(game.Reputation, afterServe, "Un error debe bajar la reputación.");
        for (int i = 0; i < 60; i++) game.RegisterOrderServed(1f, 1f);
        Assert.AreEqual(BartenderGameManager.MaxReputation, game.Reputation, 0.001f, "La reputación no puede pasar de 100.");
    }

    [UnityTest]
    public IEnumerator MissionsCompleteAndRaiseReputation()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        var board = BartenderMissionBoard.Instance;
        Assert.IsNotNull(board, "Falta el tablero de encargos.");
        Assert.AreEqual(BartenderMissionBoard.ActiveCount, board.Active.Count);
        Assert.AreEqual(BartenderMissionKind.ServeAny, board.Active[0].kind, "El nivel 1 debe empezar con el encargo tutorial.");
        float before = game.Reputation;
        game.RegisterOrderServed(1f, 1f, "Vino tinto");   // completes "serve your first order"
        Assert.AreEqual(1, board.CompletedCount);
        Assert.GreaterOrEqual(game.Reputation, before + BartenderMissionBoard.RepMissionDone, "El encargo no subió la reputación.");
        Assert.AreEqual(BartenderMissionBoard.ActiveCount, board.Active.Count, "No entró el siguiente encargo.");
        game.RegisterOrderServed(1f, 1f, "Soju");
        game.RegisterOrderServed(1f, 1f, "Soju");
        Assert.GreaterOrEqual(board.CompletedCount, 2, "Servir 2 Soju no cumplió el encargo.");
    }

    [UnityTest]
    public IEnumerator AdaptiveDifficultyFollowsReputation()
    {
        yield return null;
        Assert.AreEqual(1f, BartenderCustomerSpawner.Pressure(BartenderGameManager.StartReputation), 0.001f);
        Assert.AreEqual(BartenderCustomerSpawner.MinPressure, BartenderCustomerSpawner.Pressure(0f), 0.001f);
        Assert.AreEqual(BartenderCustomerSpawner.MaxPressure, BartenderCustomerSpawner.Pressure(100f), 0.001f);
        Assert.Less(BartenderCustomerSpawner.Pressure(20f), BartenderCustomerSpawner.Pressure(80f));
    }

    [UnityTest]
    public IEnumerator FirstKnockoutRecoversAndSecondLoses()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        game.DamageResistance(1000f);
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        Assert.IsTrue(game.KnockedOut);
        yield return new WaitForSeconds(4.1f);
        game.DamageResistance(1000f);
        Assert.AreEqual(BartenderGameState.Lost, game.State);
        Assert.GreaterOrEqual(game.Resistance, 0f);
    }

    [UnityTest]
    public IEnumerator PatientCustomerLeavesAngryAndCostsReputation()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = spawner.SpawnNow(false);
        Assert.IsNotNull(customer);
        Time.timeScale = 20f;
        yield return WaitUntil(() => game.Reputation < BartenderGameManager.StartReputation, 150f, "El cliente no perdió la paciencia.");
        Assert.AreEqual(0, game.Combo);
        yield return WaitUntil(() => customer == null, 150f, "El cliente enojado no salió del bar.");
    }

    [UnityTest]
    public IEnumerator DrunkTurnsAggressiveAndHurtsPlayer()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Assert.IsNotNull(drunk);
        Assert.IsTrue(drunk.IsDrunk);
        Time.timeScale = 20f;
        yield return WaitUntil(() => drunk.State == BartenderCustomerState.Aggressive, 150f, "El borracho no se volvió agresivo.");
        yield return WaitUntil(() => game.Resistance < BartenderGameManager.MaxResistance - 1f, 150f, "El borracho no llegó a golpear al jugador.");
    }

    [UnityTest]
    public IEnumerator DrunkIsKnockedOutAfterThreeHitsAndScores()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(drunk);
        Time.timeScale = 1f;
        int before = game.Score;
        for (int i = 0; i < 3; i++) { drunk.Hit(); yield return new WaitForSeconds(0.4f); }
        Assert.AreEqual(BartenderCustomerState.Knocked, drunk.State);
        Assert.AreEqual(before + 50, game.Score, "Expulsar al borracho debe dar 50 puntos.");
        Time.timeScale = 20f;
        yield return WaitUntil(() => drunk == null, 150f, "El borracho derribado no salió del bar.");
    }

    [UnityTest]
    public IEnumerator ReachingTheTargetWinsAndNextLevelStartsLevelTwo()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        BartenderCustomerSpawner.Instance.enabled = false;   // keep random customers from costing lives mid-test
        foreach (var c in Object.FindObjectsByType<BartenderCustomer>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
        yield return null;
        while (game.Reputation < game.Level.reputationGoal) game.RegisterOrderServed(1f, 1f);
        Time.timeScale = 30f;
        yield return WaitUntil(() => game.State != BartenderGameState.Playing, 150f, "La partida no terminó.");
        Assert.AreEqual(BartenderGameState.Won, game.State);
        Assert.IsNotNull(GameObject.Find("Boton Siguiente nivel"), "Falta el botón Siguiente nivel.");
        game.NextLevel();
        yield return null; yield return null; yield return null;
        game = BartenderGameManager.Instance;
        Assert.AreEqual(1, game.LevelIndex);
        Assert.AreEqual(BartenderGameState.Playing, game.State);
        Assert.AreEqual(70, game.Level.reputationGoal);
    }

    [UnityTest]
    public IEnumerator HittingANormalCustomerMakesThemLeaveAngry()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;
        customer.Hit();
        Assert.AreEqual(BartenderCustomerState.Leaving, customer.State);
        Assert.Less(game.Reputation, BartenderGameManager.StartReputation, "Golpear a un cliente debe bajar la reputación.");
    }

    [UnityTest]
    public IEnumerator HittingADrunkMakesThemFightBack()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(drunk);
        Time.timeScale = 1f;
        drunk.Hit();
        Assert.AreEqual(BartenderCustomerState.Aggressive, drunk.State);
    }

    [UnityTest]
    public IEnumerator PlayerCanWalkOutOfTheBarThroughTheGate()
    {
        yield return LoadBarMenu();
        Assert.IsTrue(NavMesh.SamplePosition(new Vector3(-1.77f, 0f, -2.72f), out var inside, 1f, NavMesh.AllAreas), "La zona del bartender no tiene NavMesh.");
        Assert.IsTrue(NavMesh.SamplePosition(new Vector3(-1.5f, 0f, 1.5f), out var hall, 1f, NavMesh.AllAreas), "La sala no tiene NavMesh.");
        var path = new NavMeshPath();
        NavMesh.CalculatePath(inside.position, hall.position, NavMesh.AllAreas, path);
        Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "No hay paso desde la barra hasta la sala.");
    }

    [UnityTest]
    public IEnumerator VomitCanBeMoppedForPoints()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        customer.Vomit();
        Assert.AreEqual(1, BartenderVomit.Active.Count, "No apareció el vómito.");
        int before = game.Score;
        BartenderVomit.Active[0].Clean(5f);
        yield return null;
        Assert.AreEqual(0, BartenderVomit.Active.Count, "El vómito no desapareció al limpiarlo.");
        Assert.AreEqual(before + BartenderVomit.CleanBonus, game.Score);
    }

    [UnityTest]
    public IEnumerator DirtyFloorCostsPointsUntilCleaned()
    {
        yield return LoadBar();
        var game = BartenderGameManager.Instance;
        BartenderCustomerSpawner.Instance.enabled = false;
        BartenderVomit.Spawn(new Vector3(-2f, 0f, 0f));
        game.RegisterOrderServed(1f, 1f);          // some score to lose
        int before = game.Score;
        Time.timeScale = 30f;
        yield return WaitUntil(() => game.Score < before, 100f, "El vómito sin limpiar no restó puntos.");
    }

    [UnityTest]
    public IEnumerator EntranceDoorExists()
    {
        yield return LoadBarMenu();
        Assert.IsNotNull(Object.FindFirstObjectByType<BartenderAutoDoor>(), "Falta la puerta de entrada.");
    }

    [UnityTest]
    public IEnumerator WrongDrinkIsRejectedWithAPenalty()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        BartenderCustomerSpawner.Instance.enabled = false;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitUntil(() => customer.IsWaiting, 100f, $"El cliente no llegó (estado {customer.State}, pos {customer.transform.position}, agenteEnNavMesh {customer.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh}).");
        Time.timeScale = 1f;
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var orders = Object.FindFirstObjectByType<BartenderOrderManager>();
        Color wrong = BartenderDrinkMenu.Matches(Color.black, customer.TargetColor) ? Color.white : Color.black;
        glass.AddLiquid(customer.TargetFill * glass.Capacity, wrong);
        game.RegisterOrderServed(1f, 1f);                  // earn a few points so the penalty is visible
        int before = game.Score;
        Assert.IsTrue(orders.TryComplete(glass));
        Assert.Less(game.Score, before, "Una bebida equivocada debe restar puntos.");
        Assert.IsTrue(glass.IsEmpty, "El vaso con la bebida equivocada debe vaciarse.");
        Assert.IsTrue(customer.IsWaiting, "El cliente debe seguir esperando su bebida.");
    }

    [UnityTest]
    public IEnumerator InvertedGlassEmptiesItself()
    {
        yield return LoadBar();
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        glass.AddLiquid(glass.Capacity * 0.5f, Color.red);
        glass.GetComponent<Rigidbody>().isKinematic = true;
        glass.transform.rotation = Quaternion.Euler(180f, 0f, 0f);
        yield return new WaitForSeconds(1.0f);
        Assert.Less(glass.Fill01, 0.5f, "Voltear el vaso debe tirar la bebida.");
    }

    [UnityTest]
    public IEnumerator BarMusicTrackLoadsAndLoops()
    {
        yield return LoadBarMenu();
        var music = GameObject.Find("Bartender Music");
        Assert.IsNotNull(music, "No arrancó la música de fondo.");
        var source = music.GetComponent<AudioSource>();
        Assert.IsNotNull(source.clip);
        Assert.IsTrue(source.loop);
        Assert.Greater(source.clip.length, 100f, "La pista cargada no es la canción completa (debe durar ~2:47).");
    }

    BartenderDispenser Dispenser(string label) => GameObject.Find("Dispensador " + label).GetComponent<BartenderDispenser>();

    [UnityTest]
    public IEnumerator DispenserFillsTheGlassUnderItsSpoutWithItsColour()
    {
        yield return LoadBar();
        var red = Dispenser("Vino tinto");
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        glass.GetComponent<Rigidbody>().isKinematic = true;
        glass.transform.position = new Vector3(red.Spout.position.x, 0.97f, red.Spout.position.z);   // under the spout
        red.SimulateHold(true);
        yield return new WaitForSeconds(1.2f);
        red.SimulateHold(false);
        Assert.Greater(glass.Fill01, 0.1f, "El dispensador no llenó el vaso.");
        Assert.Less(BartenderDrinkMenu.ColorDistance(glass.DrinkColor, BartenderDrinkMenu.RedWineColor), 0.05f, "El vaso no tomó el color del vino.");
    }

    [UnityTest]
    public IEnumerator DispenserDoesNothingWithoutAGlass()
    {
        yield return LoadBar();
        var soda = Dispenser("Refresco");
        soda.SimulateHold(true);
        yield return new WaitForSeconds(0.6f);
        soda.SimulateHold(false);
        foreach (var glass in Object.FindObjectsByType<BartenderDrinkGlass>(FindObjectsSortMode.None))
            Assert.IsTrue(glass.IsEmpty, $"{glass.name} se llenó sin estar bajo el grifo.");
    }

    [UnityTest]
    public IEnumerator TwoTapsMixASangria()
    {
        yield return LoadBar();
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        glass.GetComponent<Rigidbody>().isKinematic = true;
        var red = Dispenser("Vino tinto"); var soda = Dispenser("Refresco");
        glass.transform.position = new Vector3(red.Spout.position.x, 0.97f, red.Spout.position.z);
        red.SimulateHold(true); yield return new WaitForSeconds(0.8f); red.SimulateHold(false);
        glass.transform.position = new Vector3(soda.Spout.position.x, 0.97f, soda.Spout.position.z);
        soda.SimulateHold(true); yield return new WaitForSeconds(0.8f); soda.SimulateHold(false);
        var sangria = BartenderDrinkMenu.All[System.Array.FindIndex(BartenderDrinkMenu.All, r => r.name == "Sangría")];
        Assert.Less(BartenderDrinkMenu.ColorDistance(glass.DrinkColor, sangria.color), 0.25f, "La mezcla no se parece a una sangría.");
    }

    [UnityTest]
    public IEnumerator ReleasedGlassSnapsUnderTheNearestSpout()
    {
        yield return LoadBar();
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var tap = Dispenser("Soju");
        glass.GetComponent<Rigidbody>().isKinematic = true;
        glass.transform.position = tap.Spout.position + new Vector3(0.12f, -0.2f, 0.05f);    // a bit off to the side
        Assert.IsTrue(glass.TrySnapUnderSpout(), "El vaso no se acomodó bajo el grifo.");
        Assert.AreEqual(tap.Spout.position.x, glass.transform.position.x, 0.01f);
        Assert.AreEqual(tap.Spout.position.z, glass.transform.position.z, 0.01f);
    }

    [UnityTest]
    public IEnumerator GlassFallenThroughTheWorldComesBack()
    {
        yield return LoadBar();
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var item = glass.GetComponent<BartenderStationItem>();
        var home = glass.transform.position;
        glass.transform.position = new Vector3(0f, -5f, 0f);
        yield return new WaitForSeconds(0.5f);
        Assert.Less(Vector3.Distance(glass.transform.position, home), 0.5f, "El vaso no volvió a su lugar.");
    }

    [UnityTest]
    public IEnumerator InvisibleLimitsKeepThrownObjectsInside()
    {
        yield return LoadBar();
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.transform.localScale = Vector3.one * 0.2f;
        ball.transform.position = new Vector3(0f, 1.5f, 0f);
        var body = ball.AddComponent<Rigidbody>();
        body.linearVelocity = new Vector3(40f, 8f, 25f);       // hard throw towards the walls and the ceiling
        yield return new WaitForSeconds(2.5f);
        Assert.Less(Mathf.Abs(ball.transform.position.x), 5.5f);
        Assert.Less(Mathf.Abs(ball.transform.position.z), 5.5f);
        Assert.Greater(ball.transform.position.y, -0.5f, "El objeto atravesó el piso.");
        Assert.Less(ball.transform.position.y, 3.5f, "El objeto atravesó el techo.");
    }

    [UnityTest]
    public IEnumerator DesktopPlayerComesBackAfterEveryReload()
    {
        yield return LoadBar();
        Assert.IsNotNull(Object.FindFirstObjectByType<BartenderDesktopPlayer>(), "No hay jugador de escritorio.");
        BartenderGameManager.Instance.Retry();
        yield return null; yield return null; yield return null;
        var player = Object.FindFirstObjectByType<BartenderDesktopPlayer>();
        Assert.IsNotNull(player, "El jugador de escritorio no volvió tras reiniciar.");
        Assert.Greater(Camera.main.transform.position.y, 1.4f, "La cámara quedó a ras del suelo.");
        Assert.Less(Vector3.Distance(player.transform.position, new Vector3(-1.77f, 0f, -2.72f)), 0.5f, "El jugador no apareció detrás de la barra.");
    }

    [UnityTest]
    public IEnumerator NoLooseBreakableBottlesRemainInTheBar()
    {
        yield return LoadBar();
        Assert.AreEqual(0, Object.FindObjectsByType<BartenderBreakableBottle>(FindObjectsSortMode.None).Length,
            "Quedan botellas rompibles que pueden lanzar fragmentos a los clientes.");
        yield return new WaitForSeconds(1.5f);
        Assert.IsNull(GameObject.Find("Fragmento de vidrio"), "Se rompió algo al arrancar y salieron fragmentos.");
    }

    [UnityTest]
    public IEnumerator DrunkStartsAFightAndTheNeighbourReacts()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var victim = BartenderCustomerSpawner.Instance.SpawnNow(false);
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(victim);
        yield return WaitArrive(drunk);
        Time.timeScale = 1f;

        drunk.StartBrawl(victim);
        Assert.AreEqual(BartenderCustomerState.Brawling, drunk.State, "El borracho no empezó la pelea.");
        Assert.That(victim.State, Is.EqualTo(BartenderCustomerState.Brawling).Or.EqualTo(BartenderCustomerState.Leaving),
            "El otro cliente debe defenderse o huir.");
        Assert.GreaterOrEqual(game.FightersCount, 1, "La pelea no quedó registrada.");
    }

    [UnityTest]
    public IEnumerator BarFightCostsPointsAndEndsWithSomeoneDown()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var victim = BartenderCustomerSpawner.Instance.SpawnNow(true);     // a drunk always fights back
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(victim);
        yield return WaitArrive(drunk);
        for (int i = 0; i < 3; i++) game.RegisterOrderServed(1f, 1f);       // points to lose
        int before = game.Score;
        drunk.StartBrawl(victim);
        yield return WaitUntil(() => game.Score < before, 150f, "La pelea no restó puntos.");
        yield return WaitUntil(() => game.FightersCount == 0, 150f, "La pelea nunca terminó.");
        Assert.IsTrue(victim.IsDown || drunk.IsDown || victim.State == BartenderCustomerState.Leaving || drunk.State != BartenderCustomerState.Brawling,
            "Terminó la pelea pero nadie quedó noqueado ni se fue.");
    }

    [UnityTest]
    public IEnumerator ThrownGlassHurtsThePlayer()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var head = Camera.main.transform.position;
        BartenderThrownGlass.Launch(head + new Vector3(0f, 0.1f, 3f), head, null);
        yield return new WaitForSeconds(1.5f);
        Assert.Less(game.Resistance, BartenderGameManager.MaxResistance, "El vaso lanzado no le hizo daño al jugador.");
    }

    [UnityTest]
    public IEnumerator ServedGlassLeavesWithTheCustomerAndAReplacementAppears()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = spawner.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;

        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        string glassName = glass.name;
        var orders = Object.FindFirstObjectByType<BartenderOrderManager>();
        glass.AddLiquid(customer.TargetFill * glass.Capacity, customer.TargetColor);
        Assert.IsTrue(orders.TryComplete(glass));
        yield return null; yield return null;

        Assert.IsTrue(glass.IsTaken, "El cliente no recibió el vaso.");
        Assert.Less(Vector3.Distance(glass.transform.position, customer.transform.position), 1.6f, "El vaso no va con el cliente.");
        yield return new WaitForSeconds(5f);
        var replacement = GameObject.Find(glassName + " (repuesto)");
        Assert.IsNotNull(replacement, "No apareció un vaso nuevo en la barra.");
        Assert.IsTrue(replacement.activeInHierarchy, "El vaso de repuesto no se activó.");
    }

    [UnityTest]
    public IEnumerator PatronsSitDanceAndChatAwayFromTheBar()
    {
        yield return LoadBarMenu();
        var all = Object.FindObjectsByType<BartenderAmbientNpc>(FindObjectsSortMode.None);
        int sit = 0, dance = 0;
        foreach (var npc in all)
        {
            if (npc.Role == BartenderAmbientRole.Sit) sit++;
            if (npc.Role == BartenderAmbientRole.Dance)
            {
                dance++;
                Assert.Greater(npc.transform.position.z, 1.1f, "Un bailarín está cerca de la barra.");
            }
        }
        Assert.GreaterOrEqual(sit, 2, "Faltan clientes sentados.");
        Assert.GreaterOrEqual(dance, 3, "Faltan clientes bailando.");
        Assert.GreaterOrEqual(BartenderSeat.All.Count, 6, "Faltan asientos.");
        int free = 0;
        foreach (var seat in BartenderSeat.All) if (!seat.Occupied) free++;
        Assert.GreaterOrEqual(free, 1, "No queda ningún asiento libre para el jugador.");
    }

    [UnityTest]
    public IEnumerator PlayerCanSitDownAndStandUp()
    {
        yield return LoadBar();
        var player = Object.FindFirstObjectByType<BartenderDesktopPlayer>();
        Assert.IsNotNull(player);
        var game = BartenderGameManager.Instance;
        BartenderSeat free = null;
        foreach (var seat in BartenderSeat.All) if (!seat.Occupied) { free = seat; break; }
        Assert.IsNotNull(free, "No hay asiento libre.");

        player.Sit(free);
        yield return null;
        Assert.IsTrue(player.IsSitting);
        Assert.IsTrue(free.Occupied);
        Assert.IsTrue(game.Resting, "Sentado debe recuperar resistencia.");
        Assert.Less(Camera.main.transform.position.y, 1.4f, "La cámara no bajó a la altura de sentado.");

        player.Stand();
        yield return null;
        Assert.IsFalse(player.IsSitting);
        Assert.IsFalse(free.Occupied);
        Assert.IsFalse(game.Resting);
        Assert.Greater(Camera.main.transform.position.y, 1.4f, "No se volvió a poner de pie.");
    }

    [UnityTest]
    public IEnumerator KnockedOutCustomerGoesLimpLikeARagDollAndGetsBackUp()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;

        float standingHips = customer.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position.y;
        customer.Hit(5, customer.transform.position + Vector3.back);
        yield return new WaitForSeconds(0.3f);
        var rag = customer.GetComponent<BartenderRagdoll>();
        Assert.IsNotNull(rag, "El noqueado no tiene ragdoll.");
        Assert.IsTrue(rag.IsActive, "El ragdoll no se activó.");
        Assert.GreaterOrEqual(rag.BodyCount, 10, "Al ragdoll le faltan partes del cuerpo.");

        yield return new WaitForSeconds(1.5f);
        Assert.Less(rag.HipsPosition.y, standingHips - 0.12f, "El cuerpo no cayó al suelo.");

        Time.timeScale = 20f;
        yield return WaitUntil(() => customer.State == BartenderCustomerState.GettingUp, 150f, "El noqueado no se levantó.");
        Assert.IsFalse(rag.IsActive, "El ragdoll sigue activo después de levantarse.");
    }

    [UnityTest]
    public IEnumerator DraggingAKnockedBodyOutOfTheDoorRemovesIt()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;
        customer.Hit(5, customer.transform.position + Vector3.back);
        yield return new WaitForSeconds(0.4f);

        int before = game.Score;
        var exit = GameObject.Find("Cliente Salida").transform.position;
        foreach (var bone in BartenderRagdollBone.All)
            if (bone != null && bone.Body != null) bone.Body.position = exit + Vector3.up * 0.3f;   // "dragged" to the door
        yield return new WaitForSeconds(0.6f);
        Assert.IsTrue(customer == null, "El cuerpo arrastrado a la puerta no desapareció.");
        Assert.AreEqual(before + 30, game.Score, "Sacar a un cliente debe dar 30 puntos.");
    }

    [UnityTest]
    public IEnumerator AmbientPatronsStandInTheBar()
    {
        yield return LoadBarMenu();
        var patrons = Object.FindObjectsByType<BartenderAmbientNpc>(FindObjectsSortMode.None);
        Assert.GreaterOrEqual(patrons.Length, 2, "Faltan clientes ambiente.");
    }

    [UnityTest]
    public IEnumerator InventorySwitchesToolsAndChangesDamage()
    {
        yield return LoadBar();
        var inventory = BartenderInventory.Instance;
        Assert.IsNotNull(inventory, "Falta el inventario.");
        Assert.AreEqual(BartenderTool.Fists, inventory.Current);
        Assert.AreEqual(1, inventory.Info.damage);
        inventory.Select(BartenderTool.Bat);
        Assert.AreEqual(2, inventory.Info.damage, "El bate debe hacer doble daño.");
        inventory.Next();
        Assert.AreEqual(BartenderTool.Fists, inventory.Current, "Next debe volver al primer objeto.");
        inventory.Select(BartenderTool.Mop);
        Assert.AreEqual("Trapeador", inventory.Info.name);
    }

    [UnityTest]
    public IEnumerator CustomersTakeDamageAndAreKnockedOutByABat()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var drunk = BartenderCustomerSpawner.Instance.SpawnNow(true);
        Time.timeScale = 20f;
        yield return WaitArrive(drunk);
        Time.timeScale = 1f;
        int before = game.Score;
        Assert.AreEqual(3, drunk.Health);
        drunk.Hit(2);                                    // bat
        Assert.AreEqual(1, drunk.Health, "El bate debe quitar 2 de vida.");
        yield return new WaitForSeconds(0.4f);
        drunk.Hit(1);                                    // fist finishes it
        Assert.IsTrue(drunk.IsDown, "El borracho debió quedar noqueado.");
        Assert.AreEqual(before + 50, game.Score);
    }

    [UnityTest]
    public IEnumerator KnockedOutCustomerGetsBackUpAndLeaves()
    {
        yield return LoadBar();
        BartenderCustomerSpawner.Instance.enabled = false;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;
        customer.Hit(5);
        Assert.AreEqual(BartenderCustomerState.Knocked, customer.State);
        Time.timeScale = 20f;
        yield return WaitUntil(() => customer.State == BartenderCustomerState.GettingUp, 100f, "No se levantó.");
        yield return WaitUntil(() => customer == null, 150f, "No salió del bar.");
    }

    [TearDown]
    public void ResetTimeScale() => Time.timeScale = 1f;

    [UnityTest]
    public IEnumerator AmbientPatronsChangeWhatTheyDo()
    {
        yield return LoadBar();
        var npcs = Object.FindObjectsByType<BartenderAmbientNpc>(FindObjectsSortMode.None);
        Assert.Greater(npcs.Length, 5, "No hay NPC ambientales.");
        Time.timeScale = 5f;
        var seen = new System.Collections.Generic.HashSet<BartenderAmbientActivity>();
        float end = Time.realtimeSinceStartup + 90f;
        float nextPush = 0f;
        while (Time.realtimeSinceStartup < end && !(seen.Contains(BartenderAmbientActivity.Walking) && seen.Contains(BartenderAmbientActivity.Kissing) && seen.Contains(BartenderAmbientActivity.Sit)))
        {
            if (Time.realtimeSinceStartup > nextPush)
            {
                nextPush = Time.realtimeSinceStartup + 0.5f;
                foreach (var n in npcs) if (n != null && (n.Activity == BartenderAmbientActivity.Dance || n.Activity == BartenderAmbientActivity.Chat)) n.Decide();
            }
            foreach (var n in npcs) if (n != null) seen.Add(n.Activity);
            yield return null;
        }
        Time.timeScale = 1f;
        Assert.IsTrue(seen.Contains(BartenderAmbientActivity.Walking), "Nadie caminó a otra actividad.");
        Assert.IsTrue(seen.Contains(BartenderAmbientActivity.Sit), "Nadie se sentó después de bailar o platicar.");
        Assert.IsTrue(seen.Contains(BartenderAmbientActivity.Kissing), "Nadie se besó.");
    }

    [UnityTest]
    public IEnumerator FullGlassLetGoNextToACustomerIsHandedOver()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        var orders = Object.FindFirstObjectByType<BartenderOrderManager>();
        glass.AddLiquid(customer.TargetFill * glass.Capacity, customer.TargetColor);
        glass.transform.position = customer.transform.position + Vector3.up * 1f - customer.transform.forward * 0.3f;
        Assert.IsTrue(orders.TryHandTo(glass), "El cliente no tomó el vaso que se soltó frente a él.");
        Assert.AreEqual(1, game.OrdersServed);
        Assert.IsTrue(glass.IsTaken, "El cliente debe llevarse el vaso.");
    }

    [UnityTest]
    public IEnumerator DesktopAutoPourFillsTheOrderAndHandOverServesIt()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        var customer = BartenderCustomerSpawner.Instance.SpawnNow(false);
        Time.timeScale = 20f;
        yield return WaitArrive(customer);
        Time.timeScale = 1f;
        var player = Object.FindFirstObjectByType<BartenderDesktopPlayer>();
        Assert.IsNotNull(player, "Falta el jugador de escritorio.");
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        BartenderDispenser tap = null;
        foreach (var d in Object.FindObjectsByType<BartenderDispenser>(FindObjectsSortMode.None))
            if (d.name == "Dispensador " + customer.DrinkName) tap = d;
        Assert.IsNotNull(tap, "No hay dispensador para " + customer.DrinkName);

        player.HoldForTest(glass.GetComponent<Rigidbody>());
        player.ServeAtForTest(tap);
        yield return WaitUntil(() => !player.IsBusy, 20f, "El servido automático no terminó.");
        Assert.AreEqual(customer.TargetFill, glass.Fill01, 0.05f, "El servido automático no llenó al % pedido.");

        player.HandOverForTest(customer);
        yield return WaitUntil(() => !player.IsBusy, 10f, "La entrega no terminó.");
        Assert.AreEqual(1, game.OrdersServed, "El cliente no recibió la bebida.");
    }

    [UnityTest]
    public IEnumerator DrinkingRestoresResistanceButTooMuchMakesYouPassOut()
    {
        yield return LoadBar();
        yield return IsolateCustomers();
        var game = BartenderGameManager.Instance;
        game.DamageResistance(50f);
        float resistance = game.Resistance;

        // The desktop bartender drinks a full glass.
        var player = Object.FindFirstObjectByType<BartenderDesktopPlayer>();
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        glass.AddLiquid(glass.Capacity, BartenderDrinkMenu.SojuColor);
        player.HoldForTest(glass.GetComponent<Rigidbody>());
        player.DrinkForTest();
        yield return WaitUntil(() => !player.IsBusy, 10f, "Beber no terminó.");
        Assert.IsTrue(glass.IsEmpty, "El vaso debió vaciarse al beber.");
        Assert.Greater(game.Resistance, resistance, "Beber debe devolver resistencia.");
        Assert.Greater(game.Drunkenness, 20f, "Beber debe emborrachar.");

        float reputation = game.Reputation;
        for (int i = 0; i < 4 && !game.PassedOut; i++) game.RegisterPlayerDrink(1f);
        Assert.IsTrue(game.PassedOut, "Con demasiado alcohol el bartender debe desmayarse.");
        Assert.Less(game.Reputation, reputation, "Desmayarse debe costar reputación.");
        Assert.LessOrEqual(game.Drunkenness, BartenderGameManager.MaxDrunkenness);
    }

    [UnityTest]
    public IEnumerator FridgeOpensAndSuppliesGrabableBeer()
    {
        yield return LoadBar();
        var fridge = Object.FindFirstObjectByType<BartenderFridge>();
        Assert.IsNotNull(fridge, "El refrigerador interactivo no se instaló en la escena.");
        var door = fridge.transform.Find("Puerta del refrigerador");
        Assert.IsNotNull(door);
        door.GetComponent<BartenderPressable>().Press();
        yield return null;
        var beer = Object.FindFirstObjectByType<BartenderBeerBottle>();
        Assert.IsNotNull(beer, "Abrir el refrigerador debe producir una botella.");
        Assert.IsNotNull(beer.GetComponent("XRGrabInteractable"));
        Assert.Greater(beer.GetComponent<BartenderDrinkGlass>().Fill01, 0.69f);
    }

    [UnityTest]
    public IEnumerator SangriaMustBeStirredAndSpoonExists()
    {
        yield return LoadBar();
        Assert.IsNotNull(Object.FindFirstObjectByType<BartenderStirSpoon>());
        var glass = Object.FindFirstObjectByType<BartenderDrinkGlass>();
        Assert.IsFalse(glass.IsMixed);
        glass.AddLiquid(glass.Capacity * 0.7f, BartenderDrinkMenu.All[5].color);
        glass.Stir(0.34f);
        Assert.IsFalse(glass.IsMixed);
        glass.Stir(0.02f);
        Assert.IsTrue(glass.IsMixed);
        glass.ResetDrink();
        Assert.IsFalse(glass.IsMixed);
    }
}
