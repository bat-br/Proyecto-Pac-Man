using UnityEngine;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

public class VRWalk : MonoBehaviour
{
    public float speed = 3.0f;
    public Transform vrCamera;

    public bool PuedeCaminar { get; set; } = true;

    private JoystickBluetooth mandoLPG;
    private CharacterController cc;

    public Vector3 Rumbo
    {
        get
        {
            Vector3 direccion = vrCamera.forward;
            direccion.y = 0f;
            return direccion.normalized;
        }
    }

    public void PrepararMando(JoystickBluetooth mando)
    {
        mandoLPG = mando;
    }

    void Start()
    {
        cc = GetComponent<CharacterController>();

        if (vrCamera == null && Camera.main != null)
            vrCamera = Camera.main.transform;

        if (TryGetComponent<NavMeshAgent>(out var agente))
            agente.enabled = false;

        if (mandoLPG == null)
            mandoLPG = GetComponent<JoystickBluetooth>() ?? gameObject.AddComponent<JoystickBluetooth>();
    }

    void Update()
    {
        if (!PuedeCaminar || cc == null || vrCamera == null)
            return;

#if UNITY_EDITOR
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.qKey.isPressed) transform.Rotate(0f, -90f * Time.deltaTime, 0f);
            if (kb.eKey.isPressed) transform.Rotate(0f, 90f * Time.deltaTime, 0f);
        }
#endif

        Vector2 ejes = LeerEntrada();
        if (ejes.sqrMagnitude < 0.0001f)
            return;

        Vector3 adelante = vrCamera.forward;
        adelante.y = 0f;
        adelante.Normalize();

        Vector3 derecha = vrCamera.right;
        derecha.y = 0f;
        derecha.Normalize();

        Vector3 direccion = adelante * ejes.y + derecha * ejes.x;
        if (direccion.sqrMagnitude > 1f)
            direccion.Normalize();

        cc.SimpleMove(direccion * speed);
    }

    private Vector2 LeerEntrada()
    {
        if (mandoLPG != null && mandoLPG.Recibiendo)
            return mandoLPG.Ejes;

#if UNITY_EDITOR
        float h = 0f, v = 0f;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) h += 1f;
            if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) h -= 1f;
            if (kb.upArrowKey.isPressed || kb.wKey.isPressed) v += 1f;
            if (kb.downArrowKey.isPressed || kb.sKey.isPressed) v -= 1f;
        }
        return new Vector2(h, v);
#else
        return Vector2.zero;
#endif
    }
}