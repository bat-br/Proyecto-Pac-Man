using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

public class SistemaMonedas : MonoBehaviour
{
    [Header("Referencias")]
    public Transform player;
    public Transform entrance;
    public Transform exit;
    public TextMeshProUGUI textoContador; // Opcional: texto de UI para mostrar "Monedas: 0/10"
    public GameObject prefabMoneda;       // Opcional: si lo dejas vacío crea monedas doradas automáticamente

    [Header("Configuración")]
    public int cantidadMonedas = 10;
    public int puntosPorMoneda = 100;
    public float radioRecoleccion = 0.9f;
    public float distanciaMinEntreMonedas = 2.5f;
    public bool requerirTodasParaSalir = true;

    private readonly List<Transform> monedas = new();
    private Material materialOro;

    public int Recogidas { get; private set; }
    public int Total { get; private set; }
    public int PuntosGanados => Recogidas * puntosPorMoneda;
    public bool TodasRecogidas => !requerirTodasParaSalir || (Total > 0 && Recogidas >= Total);

    public void ReiniciarMonedas()
    {
        LimpiarMonedas();
        Recogidas = 0;
        GenerarMonedas();
        ActualizarTexto();
    }

    void Update()
    {
        if (player == null || monedas.Count == 0) return;

        float radioSqr = radioRecoleccion * radioRecoleccion;
        for (int i = monedas.Count - 1; i >= 0; i--)
        {
            Transform moneda = monedas[i];
            moneda.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);

            Vector3 delta = player.position - moneda.position;
            if (delta.x * delta.x + delta.z * delta.z > radioSqr || Mathf.Abs(delta.y) > 2f)
                continue;

            // Evita recoger monedas a través de una pared
            if (NavMesh.SamplePosition(player.position, out var piso, 3f, NavMesh.AllAreas) &&
                NavMesh.Raycast(piso.position, moneda.position - Vector3.up * 0.85f, out _, NavMesh.AllAreas))
                continue;

            monedas.RemoveAt(i);
            Destroy(moneda.gameObject);
            Recogidas++;
            ActualizarTexto();
        }
    }

    private void GenerarMonedas()
    {
        if (entrance == null || exit == null) return;
        if (!NavMesh.SamplePosition(entrance.position, out var inicio, 4f, NavMesh.AllAreas)) return;

        var path = new NavMeshPath();
        float distMinSqr = distanciaMinEntreMonedas * distanciaMinEntreMonedas;

        for (int intento = 0; intento < 300 && monedas.Count < cantidadMonedas; intento++)
        {
            Vector3 muestra = new Vector3(
                Mathf.Lerp(entrance.position.x, exit.position.x, Random.value),
                inicio.position.y,
                Mathf.Lerp(entrance.position.z, exit.position.z, Random.value)
            );

            if (!NavMesh.SamplePosition(muestra, out var hit, 2f, NavMesh.AllAreas)) continue;
            if (NavMesh.FindClosestEdge(hit.position, out var borde, NavMesh.AllAreas) && borde.distance < 0.25f) continue;

            Vector3 pos = hit.position + Vector3.up * 0.85f;
            if (Vector3.Distance(pos, entrance.position) < 2f || Vector3.Distance(pos, exit.position) < 2f) continue;
            if (monedas.Exists(m => (m.position - pos).sqrMagnitude < distMinSqr)) continue;
            if (!NavMesh.CalculatePath(inicio.position, hit.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete) continue;

            GameObject moneda = CrearVisualMoneda(pos);
            moneda.name = $"Moneda_{monedas.Count + 1}";
            monedas.Add(moneda.transform);
        }

        Total = monedas.Count;
    }

    private GameObject CrearVisualMoneda(Vector3 pos)
    {
        if (prefabMoneda != null)
            return Instantiate(prefabMoneda, pos, Quaternion.identity, transform);

        GameObject disco = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(disco.GetComponent<Collider>());
        disco.transform.SetParent(transform, true);
        disco.transform.position = pos;
        disco.transform.localScale = new Vector3(0.45f, 0.05f, 0.45f);
        disco.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        var renderer = disco.GetComponent<Renderer>();
        if (materialOro == null)
        {
            materialOro = new Material(renderer.sharedMaterial);
            materialOro.color = new Color(1f, 0.78f, 0.1f);
        }
        renderer.sharedMaterial = materialOro;
        return disco;
    }

    private void ActualizarTexto()
    {
        if (textoContador == null) return;
        textoContador.text = $"Monedas: {Recogidas}/{Total}  |  {PuntosGanados} pts" +
                             (TodasRecogidas && Total > 0 ? "\n¡Salida abierta!" : "");
    }

    private void LimpiarMonedas()
    {
        foreach (var m in monedas)
            if (m != null) Destroy(m.gameObject);
        monedas.Clear();
    }

    void OnDestroy()
    {
        if (materialOro != null) Destroy(materialOro);
    }
}