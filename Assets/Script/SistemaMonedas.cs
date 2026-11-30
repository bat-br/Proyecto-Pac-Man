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
                                          // Agrega esta variable debajo de public TextMeshProUGUI textoContador;
    public GameObject hudObjeto; // El Canvas del HUD para prenderlo solo al jugar

    // Agrega este método público:
    public void MostrarHUD(bool activo)
    {
        if (hudObjeto != null) hudObjeto.SetActive(activo);
    }

    // Reemplaza ActualizarTexto() por este:
    private void ActualizarTexto()
    {
        if (textoContador == null) return;

        string objetivo = (TodasRecogidas && Total > 0)
            ? "<color=#4CFF7A>¡Listo! Corre a la SALIDA</color>"
            : "Objetivo: Recoge todas las monedas y evita a los fantasmas";

        textoContador.text = $"{objetivo}\n<color=#FFD853>Monedas: {Recogidas}/{Total}</color>   |   Puntos: {PuntosGanados}";
    }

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

        var tri = NavMesh.CalculateTriangulation();
        if (tri.indices.Length < 3) return;

        var path = new NavMeshPath();
        float distMinSqr = distanciaMinEntreMonedas * distanciaMinEntreMonedas;
        int totalTriangulos = tri.indices.Length / 3;

        for (int intento = 0; intento < 600 && monedas.Count < cantidadMonedas; intento++)
        {
            int t = Random.Range(0, totalTriangulos) * 3;
            Vector3 v1 = tri.vertices[tri.indices[t]];
            Vector3 v2 = tri.vertices[tri.indices[t + 1]];
            Vector3 v3 = tri.vertices[tri.indices[t + 2]];
            float r1 = Random.value;
            float r2 = Random.value;
            if (r1 + r2 > 1f) { r1 = 1f - r1; r2 = 1f - r2; }
            Vector3 punto = v1 + r1 * (v2 - v1) + r2 * (v3 - v1);

            if (!NavMesh.SamplePosition(punto, out var hit, 1.5f, NavMesh.AllAreas)) continue;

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