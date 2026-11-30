using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

[DefaultExecutionOrder(-100), DisallowMultipleComponent]
public class JoystickBluetooth : MonoBehaviour
{
    [Header("Ajustes de ejes")]
    public bool invertirX = false;
    public bool invertirY = true;
    [Range(0f, 0.5f)]
    public float zonaMuerta = 0.15f;

    [Header("Lectura en vivo")]
    [SerializeField] private bool recibiendo, clic, switch2, switch3;
    [SerializeField] private int x, y; // -100 a +100

    public Vector2 Ejes => new Vector2(x / 100f, y / 100f);
    public bool Clic => clic;
    public bool Recibiendo => recibiendo;
    public bool Switch2 => switch2;
    public bool Switch3 => switch3;

    private InputDevice mando;
    private ButtonControl b2, b3;

    private static bool NombreLpg(string nombre)
    {
        return !string.IsNullOrEmpty(nombre) &&
            nombre.Replace("-", "").Replace(" ", "").IndexOf(
                "MandoLPG", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void OnEnable()
    {
        InputSystem.onDeviceChange += AlCambiar;
        Buscar();
    }

    private void OnDisable()
    {
        InputSystem.onDeviceChange -= AlCambiar;
        mando = null;
        SinMando();
    }

    private void AlCambiar(InputDevice d, InputDeviceChange cambio) => Buscar();

    private void Buscar()
    {
        mando = null;
        b2 = b3 = null;
        InputDevice unico = null;
        int joysticks = 0;

        foreach (var d in InputSystem.devices)
        {
            if (!d.enabled || (!(d is Joystick) && !(d is Gamepad))) continue;
            if (NombreLpg(d.description.product) || NombreLpg(d.displayName) || NombreLpg(d.name))
            {
                mando = d;
                break;
            }
            unico = d;
            joysticks++;
        }

        if (mando == null && joysticks == 1) mando = unico;

        if (mando is Joystick)
        {
            b2 = mando.TryGetChildControl<ButtonControl>("button2");
            b3 = mando.TryGetChildControl<ButtonControl>("button3");
        }

        if (mando == null) SinMando();
    }

    private float LeerEje(AxisControl eje)
    {
        if (eje == null) return 0f;

        // Windows entrega 0..255 (centro 128) y Unity lo lee como SBIT/8b (-128..+127)
        if (eje.stateBlock.format == InputStateBlock.FormatSBit && eje.stateBlock.sizeInBits == 8)
        {
            float u = eje.ReadUnprocessedValue();
            if (eje.invert) u = -u;
            int s = Mathf.Clamp(Mathf.RoundToInt(u * 127f), -128, 127);
            byte b = unchecked((byte)(sbyte)s);
            return Mathf.Clamp((b - 128) / 127f, -1f, 1f);
        }

        return Mathf.Clamp(eje.ReadValue(), -1f, 1f);
    }

    private void Update()
    {
        if (mando is Joystick j && j.added && j.enabled)
        {
            Mostrar(new Vector2(LeerEje(j.stick.x), LeerEje(j.stick.y)),
                j.trigger != null && j.trigger.isPressed,
                b2 != null && b2.isPressed,
                b3 != null && b3.isPressed);
            Debug.Log($"rawY={j.stick.y.ReadUnprocessedValue():F4} | invert={j.stick.y.invert} | Y={y}");
        }
        else if (mando is Gamepad g && g.added && g.enabled)
        {
            Mostrar(g.leftStick.ReadValue(), g.buttonSouth.isPressed,
                g.buttonEast.isPressed, g.buttonWest.isPressed);
        }
        else
        {
            SinMando();
        }
    }

    private void Mostrar(Vector2 ejes, bool b1, bool b2, bool b3)
    {
        if (invertirX) ejes.x = -ejes.x;
        if (invertirY) ejes.y = -ejes.y;

        ejes.x = Mathf.Abs(ejes.x) < zonaMuerta ? 0f : Mathf.Clamp(ejes.x, -1f, 1f);
        ejes.y = Mathf.Abs(ejes.y) < zonaMuerta ? 0f : Mathf.Clamp(ejes.y, -1f, 1f);

        x = Mathf.RoundToInt(ejes.x * 100f);
        y = Mathf.RoundToInt(ejes.y * 100f);
        clic = b1;
        switch2 = b2;
        switch3 = b3;
        recibiendo = true;
    }

    private void SinMando()
    {
        x = y = 0;
        recibiendo = clic = switch2 = switch3 = false;
    }
}