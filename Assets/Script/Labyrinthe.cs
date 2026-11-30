using UnityEngine;
using System.Collections.Generic;
using UnityEngine.AI;
using System;
using System.Threading;

public class Labyrinthe : MonoBehaviour
{
    public enum GhostRole
    {
        Blinky,         // FantasmaRojo: Persecución directa
        Pinky,          // FantasmaRosa: Emboscada frontal
        Inky,           // FantasmaAzul: Flanqueo con Blinky
        Clyde,          // FantasmaAmarillo: Huye si está cerca
        ExitGuardian,   // FantasmaAzulF: Bloquea el camino a la salida
        RearGuard,      // FantasmaAzul2: Corta la retirada por la espalda
        SideFlanker,    // FantasmaBlanco1: Rodea por el costado
        Sentinel        // FantasmaBlanco2: Patrulla y caza si te acercas
    }

    [Header("Objetos en la escena")]
    public GameObject player;
    public Transform entrance;
    public Transform exit;
    public GameObject winCanvas;
    public Transform clydeCorner;

    [Header("Menu y Teletransporte")]
    public GameObject menuCanvas;
    public Transform menuSpawn;

    [Header("Base de Datos")]
    public BDSQL baseDeDatos;
    public int puntosDePartida = 1000;
    public SistemaMonedas sistemaMonedas;
    public int penalizacionPorCaptura = 100;
    private int capturasEnPartida = 0;

    [Header("Variables de configuracion")]
    public float detectionRange = 1f;
    public float exitRange = 1f;
    public float minDistanceFromEntrance = 3f;
    public int aiUpdateIntervalMs = 150;
    public float sentinelDetectionRange = 8f;

    [Header("Separacion entre fantasmas")]
    public float separationRadius = 1.3f;
    public float separationDistance = 1.8f;

    // Agentes de IA
    List<NavMeshAgent> agents = new();
    GhostRole[] agentRoles;
    int blinkyIndex = 0;

    NavMeshTriangulation triangulation;
    Vector3 entrancePos;

    // Variables de estado
    float detectionRangeSqr;
    float exitRangeSqr;
    float minDistanceSqr;
    float sentinelRangeSqr;
    private volatile bool gameWon = false;
    private volatile bool gameStarted = false;

    // CONCURRENCIA
    private Queue<Action> mainThreadActions = new Queue<Action>();
    private Thread aiThread;    //Hilo secundario
    private volatile bool isRunning = false;    //Controla el ciclo de vida del hilo secundario

    private readonly object stateLock = new object();
    private Vector3 sharedPlayerPos;
    private Vector3 sharedPlayerForward;
    private Vector3[] sharedAgentPositions;
    private Vector3 sharedClydeCorner;
    private Vector3 sharedExitPos;
    private Vector3[] sharedPatrolPoints;
    private int currentPatrolIndex = 0;

    System.Random mainRandom = new();

    void Start()
    {
        entrancePos = entrance.position;
        triangulation = NavMesh.CalculateTriangulation();

        detectionRangeSqr = detectionRange * detectionRange;
        exitRangeSqr = exitRange * exitRange;
        minDistanceSqr = minDistanceFromEntrance * minDistanceFromEntrance;
        sentinelRangeSqr = sentinelDetectionRange * sentinelDetectionRange;

        if (winCanvas != null) winCanvas.SetActive(false);
        if (menuCanvas != null) menuCanvas.SetActive(true);
        if (sistemaMonedas != null) sistemaMonedas.MostrarHUD(false);
        if (menuSpawn != null) TeleportPlayerTo(menuSpawn.position);

        FindAllEnemies();

        // Mantener a los fantasmas congelados mientras estás en el menú
        foreach (var agent in agents)
        {
            agent.isStopped = true;
        }

        sharedPatrolPoints = new Vector3[6];
        for (int i = 0; i < sharedPatrolPoints.Length; i++)
        {
            sharedPatrolPoints[i] = GetValidRandmPosition();
        }
        //Inicializa los datos compartidos antes de arrancar el hilo secunsario
        sharedAgentPositions = new Vector3[agents.Count];
        sharedClydeCorner = clydeCorner != null ? clydeCorner.position : entrancePos;
        sharedExitPos = exit != null ? exit.position : entrancePos;
        UpdateSharedState();
        //Se abre el hilo secundario
        isRunning = true;
        aiThread = new Thread(GhostAILoop);
        aiThread.IsBackground = true;
        aiThread.Start();
    }

    void Update()
    {
#if UNITY_EDITOR
        if (!gameStarted && UnityEngine.InputSystem.Keyboard.current != null &&
            UnityEngine.InputSystem.Keyboard.current.enterKey.wasPressedThisFrame)
        {
            StartGame();
            return;
        }
#endif
        //Si estamos en el menu, pausa todo
        if (!gameStarted || gameWon) return;

        Vector3 playerPos = player.transform.position;
        bool playerCaught = false;
        //Verifica si aulgun fantasma activo esta dentro del rango de captura
        foreach (var agent in agents)
        {
            if (!agent.enabled) continue;
            if ((agent.transform.position - playerPos).sqrMagnitude < detectionRangeSqr)
            {
                playerCaught = true;
                break;
            }
        }
        //Si atraparon al jugador, regresa a la entrada y reubica todos los fantasmas
        if (playerCaught)
        {
            capturasEnPartida++;
            TeleportPlayerToEntrance();
            RelocateAllNPC();
            return;
        }
        //Condicion de victoria
        if ((playerPos - exit.position).sqrMagnitude < exitRangeSqr &&
            (sistemaMonedas == null || sistemaMonedas.TodasRecogidas))
        {
            int puntosBase = (sistemaMonedas != null) ? sistemaMonedas.PuntosGanados : 1000;
            puntosDePartida = Mathf.Max(0, puntosBase - (capturasEnPartida * penalizacionPorCaptura));
            WinGame();
            return;
        }
        //Actuliza las posiciones que leera el hilo secundario en su siguiente ciclo
        UpdateSharedState();
        //Ejecuta el hilo principal las órdenes enlocadas por el hilo de IA
        lock (mainThreadActions)
        {
            while (mainThreadActions.Count > 0)
            {
                mainThreadActions.Dequeue().Invoke();
            }
        }
    }

    // CONTROL DE PANTALLAS Y TELETRANSPORTE 

    public void StartGame()
    {
        if (menuCanvas != null) menuCanvas.SetActive(false);
        if (winCanvas != null) winCanvas.SetActive(false);
        if (sistemaMonedas != null) sistemaMonedas.ReiniciarMonedas();
        if (sistemaMonedas != null) sistemaMonedas.MostrarHUD(true);
        gameWon = false;
        capturasEnPartida = 0;

        if (baseDeDatos != null)
        {
            baseDeDatos.registroBoleano = true; // Permite registrar puntaje en esta nueva partida
        }

        TeleportPlayerTo(entrancePos);
        RelocateAllNPC();

        foreach (var agent in agents)
        {
            agent.isStopped = false;
        }

        gameStarted = true;
    }
    //Detiene la partida actual, congela todo
    public void ReturnToMenu()
    {
        gameStarted = false;
        gameWon = false;

        if (winCanvas != null) winCanvas.SetActive(false);
        if (menuCanvas != null) menuCanvas.SetActive(true);
        if (sistemaMonedas != null) sistemaMonedas.MostrarHUD(false);

        foreach (var agent in agents)
        {
            agent.isStopped = true;
        }

        if (menuSpawn != null) TeleportPlayerTo(menuSpawn.position);
    }
    //Invoca desde la UI de victoria para guardar el puntaje
    public void GuardarYMostrarLeaderboard()
    {
        if (baseDeDatos != null)
        {
            baseDeDatos.GuardarNuevaPuntuacion(puntosDePartida);
        }
    }
    //Teletransporta al jugador desactivando los controles
    void TeleportPlayerTo(Vector3 targetPos)
    {
        var nav = player.GetComponent<NavMeshAgent>();
        var cc = player.GetComponent<CharacterController>();

        if (nav != null) nav.enabled = false;
        if (cc != null) cc.enabled = false;

        player.transform.position = targetPos;

        if (cc != null) cc.enabled = true;
        if (nav != null) nav.enabled = true;
    }

    void TeleportPlayerToEntrance()
    {
        TeleportPlayerTo(entrancePos);
    }
    //Finaliza la partida como victoria, detiene a los fantamas y muestra la pantalla lo resultados
    void WinGame()
    {
        gameWon = true;

        foreach (var agent in agents)
        {
            agent.isStopped = true;
        }

        if (winCanvas != null) winCanvas.SetActive(true);
        if (sistemaMonedas != null) sistemaMonedas.MostrarHUD(false);
    }

    // hilo secundario, coia las posiciones actuales desde los TRransforms de Unity hacia variables seguras para hilos

    private void UpdateSharedState()
    {
        lock (stateLock)
        {
            sharedPlayerPos = player.transform.position;
            sharedPlayerForward = player.transform.forward;

            for (int i = 0; i < agents.Count; i++)
            {
                if (agents[i] != null)
                {
                    sharedAgentPositions[i] = agents[i].transform.position;
                }
            }
        }
    }
    //Bucle ejecutado en el hilo secundario, Calcula destinos, y detecta atascos
    //Encola actualizaciones de MeshAgent para que se apliquen en el hilo principal
    private void GhostAILoop()
    {
        Vector3[] lastPositions = new Vector3[agents.Count];
        int[] stuckTicks = new int[agents.Count];
        int[] unstuckBoostTicks = new int[agents.Count];

        while (isRunning)
        {
            //Espera el intervalo configurado para no saturar la CPU
            Thread.Sleep(aiUpdateIntervalMs);
            //Si la partida esta en menu o termino, el hilo se inactiva
            if (!gameStarted || gameWon) continue;

            Vector3 pPos;
            Vector3 pFwd;
            Vector3[] aPos;
            Vector3 corner;
            Vector3 exitPos;
            // Toma una instantánea local del estado compartido minimizando el tiempo de bloqueo
            lock (stateLock)
            {
                if (sharedAgentPositions == null || sharedAgentPositions.Length == 0) continue;

                pPos = sharedPlayerPos;
                pFwd = sharedPlayerForward;
                aPos = (Vector3[])sharedAgentPositions.Clone();
                corner = sharedClydeCorner;
                exitPos = sharedExitPos;
            }

            for (int i = 0; i < aPos.Length; i++)
            {
                int ghostIndex = i;
                // Sistema anti-atasco: si el fantasma se movió menos de 0.15m (0.15^2 = 0.0225) durante 5 ciclos
                if ((aPos[i] - lastPositions[i]).sqrMagnitude < 0.0225f)
                {
                    stuckTicks[i]++;
                    if (stuckTicks[i] >= 5)
                    {
                        unstuckBoostTicks[i] = 8;// Durante 8 ciclos irá directo hacia el jugador
                        stuckTicks[i] = 0;

                        if (agentRoles[i] == GhostRole.Sentinel)
                        {
                            currentPatrolIndex = (currentPatrolIndex + 1) % sharedPatrolPoints.Length;
                        }
                    }
                }
                else
                {
                    stuckTicks[i] = 0;
                }
                lastPositions[i] = aPos[i];

                Vector3 targetDestination;
                if (unstuckBoostTicks[i] > 0)
                {
                    unstuckBoostTicks[i]--;
                    targetDestination = pPos;
                }
                else
                {
                    targetDestination = CalculateGhostTarget(ghostIndex, pPos, pFwd, aPos, corner, exitPos);
                }

                Vector3 fallbackPlayerPos = pPos;

                lock (mainThreadActions)
                {
                    mainThreadActions.Enqueue(() =>
                    {
                        if (ghostIndex < agents.Count && agents[ghostIndex] != null &&
                            agents[ghostIndex].enabled && !agents[ghostIndex].isStopped)
                        {
                            if (NavMesh.SamplePosition(targetDestination, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                            {
                                agents[ghostIndex].SetDestination(hit.position);
                            }
                            else
                            {
                                agents[ghostIndex].SetDestination(fallbackPlayerPos);
                            }
                        }
                    });
                }
            }
        }
    }
    //Determina la posicion de un fantasma segun su role
    private Vector3 CalculateGhostTarget(int index, Vector3 playerPos, Vector3 playerFwd, Vector3[] agentPositions, Vector3 corner, Vector3 exitPos)
    {
        Vector3 roleTarget;

        switch (agentRoles[index])
        {
            case GhostRole.Blinky:
                roleTarget = playerPos;
                break;

            case GhostRole.Pinky:
                roleTarget = playerPos + (playerFwd * 4f);
                break;

            case GhostRole.Inky:
                Vector3 pivot = playerPos + (playerFwd * 2f);
                Vector3 blinkyPos = agentPositions[blinkyIndex];
                roleTarget = pivot + (pivot - blinkyPos);
                break;

            case GhostRole.Clyde:
                float distSqr = (agentPositions[index] - playerPos).sqrMagnitude;
                roleTarget = (distSqr > 36f) ? playerPos : corner;
                break;

            case GhostRole.ExitGuardian:
                roleTarget = Vector3.Lerp(exitPos, playerPos, 0.35f);
                break;

            case GhostRole.RearGuard:
                roleTarget = playerPos - (playerFwd * 3.5f);
                break;

            case GhostRole.SideFlanker:
                Vector3 playerRight = Vector3.Cross(Vector3.up, playerFwd).normalized;
                roleTarget = playerPos + (playerRight * 4f);
                break;

            case GhostRole.Sentinel:
                if ((agentPositions[index] - playerPos).sqrMagnitude < sentinelRangeSqr)
                {
                    roleTarget = playerPos;
                }
                else
                {
                    Vector3 patrolTarget = sharedPatrolPoints[currentPatrolIndex];
                    if ((agentPositions[index] - patrolTarget).sqrMagnitude < 4f)
                    {
                        currentPatrolIndex = (currentPatrolIndex + 1) % sharedPatrolPoints.Length;
                        patrolTarget = sharedPatrolPoints[currentPatrolIndex];
                    }
                    roleTarget = patrolTarget;
                }
                break;

            default:
                roleTarget = playerPos;
                break;
        }
        // Combina la dirección hacia el objetivo con la repulsión de otros fantasmas cercanos
        Vector3 repulsion = CalculateSeparation(index, agentPositions);
        if (repulsion != Vector3.zero)
        {
            Vector3 toTarget = (roleTarget - agentPositions[index]).normalized;
            Vector3 blendedDir = (toTarget + repulsion.normalized * 1.2f).normalized;
            return agentPositions[index] + (blendedDir * separationDistance);
        }

        return roleTarget;
    }
    //Calculamos el vector para repeler y evitar que los fantasmas se crucen o encimen
    private Vector3 CalculateSeparation(int index, Vector3[] agentPositions)
    {
        Vector3 myPos = agentPositions[index];
        Vector3 repulsion = Vector3.zero;
        float radiusSqr = separationRadius * separationRadius;

        for (int j = 0; j < agentPositions.Length; j++)
        {
            if (j == index) continue;

            Vector3 diff = myPos - agentPositions[j];
            diff.y = 0f;

            float sqrDist = diff.sqrMagnitude;
            if (sqrDist < radiusSqr)
            {
                if (sqrDist < 0.0001f)
                {
                    float angle = index * 0.785f;
                    repulsion += new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
                }
                else
                {
                    repulsion += diff.normalized / (float)Math.Sqrt(sqrDist);
                }
            }
        }

        return repulsion;
    }
    //cirre del hilo secundario al cerra el juego
    void OnDestroy()
    {
        isRunning = false;
        if (aiThread != null && aiThread.IsAlive)
        {
            aiThread.Join(100);
        }
    }

    public void RelocateAllNPC()
    {
        if (triangulation.vertices.Length == 0) return;

        lock (mainThreadActions)
        {
            mainThreadActions.Clear();
        }

        foreach (var agent in agents)
        {
            agent.enabled = false;
            agent.transform.position = GetValidRandmPosition();
            agent.enabled = true;
        }
    }

    public Vector3 GetValidRandmPosition()
    {
        Vector3 pos;
        do
        {
            int t = mainRandom.Next(0, triangulation.indices.Length / 3) * 3;
            Vector3 v1 = triangulation.vertices[triangulation.indices[t]];
            Vector3 v2 = triangulation.vertices[triangulation.indices[t + 1]];
            Vector3 v3 = triangulation.vertices[triangulation.indices[t + 2]];
            float r1 = (float)mainRandom.NextDouble();
            float r2 = (float)mainRandom.NextDouble();
            if (r1 + r2 > 1f)
            {
                r1 = 1f - r1;
                r2 = 1f - r2;
            }
            pos = v1 + r1 * (v2 - v1) + r2 * (v3 - v1);
        }
        while ((pos - entrancePos).sqrMagnitude < minDistanceSqr);
        return pos;
    }
    //Asiganamos prioridades on el tag "Enemy"
    void FindAllEnemies()
    {
        agents.Clear();
        List<GhostRole> rolesList = new();
        int priority = 20;

        foreach (var agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
        {
            if (!agent.CompareTag("Enemy")) continue;

            agent.avoidancePriority = Mathf.Clamp(priority, 0, 99);
            priority += 5;

            GhostRole role = AssignRoleByName(agent.name, rolesList.Count);
            if (role == GhostRole.Blinky)
            {
                blinkyIndex = agents.Count;
            }

            agents.Add(agent);
            rolesList.Add(role);
        }

        agentRoles = rolesList.ToArray();
    }
    //Mapea el nombre del objeto fantasma en la jerarquía a su rol correspondiente
    private GhostRole AssignRoleByName(string ghostName, int fallbackIndex)
    {
        switch (ghostName)
        {
            case "FantasmaRojo": return GhostRole.Blinky;
            case "FantasmaRosa": return GhostRole.Pinky;
            case "FantasmaAzul": return GhostRole.Inky;
            case "FantasmaAmarillo": return GhostRole.Clyde;
            case "FantasmaAzulF": return GhostRole.ExitGuardian;
            case "FantasmaAzul2": return GhostRole.RearGuard;
            case "FantasmaBlanco1": return GhostRole.SideFlanker;
            case "FantasmaBlanco2": return GhostRole.Sentinel;
            default: return (GhostRole)(fallbackIndex % 8);
        }
    }
}