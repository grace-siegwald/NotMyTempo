using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Switches which whole gun the player holds. "Weapon 1/2/3" pick a slot, "Previous"/"Next" cycle.
/// A holstered gun is hidden and its archetype is turned off so it can't fire,
/// but its overheat keeps cooling. Disabling this component lowers the held gun (used on death).
/// </summary>
public class GunSwitcher : MonoBehaviour
{
    [Header("Guns")]
    [Tooltip("The guns in slot order. Each needs exactly one FireArchetype")]
    [SerializeField] private Gun[] guns;
    [Tooltip("Which slot is held when the game starts (0 = first)")]
    [Min(0)]
    [SerializeField] private int startingSlot;

    [Header("Input")]
    [Tooltip("\"Player/Weapon 1\", \"Player/Weapon 2\", \"Player/Weapon 3\", in slot order")]
    [SerializeField] private InputActionReference[] slotActions;
    [Tooltip("\"Player/Previous\". Cycles to the previous slot")]
    [SerializeField] private InputActionReference previousAction;
    [Tooltip("\"Player/Next\". Cycles to the next slot")]
    [SerializeField] private InputActionReference nextAction;

    [Header("HUD")]
    [Tooltip("Optional. Pointed at the held gun's overheat on every switch")]
    [SerializeField] private WeaponOverheatHUD overheatHUD;

    public event System.Action<Gun> Switched; // after every switch. The groove system can judge the beat here later

    public Gun HeldGun { get; private set; }
    public int HeldSlot { get; private set; } = -1;

    /// <summary>Holsters the current gun and holds the one in the given slot.</summary>
    public void SwitchTo(int slot)
    {
        bool isValidSlot = slot >= 0 && slot < guns.Length;
        if (!isValidSlot || slot == HeldSlot)
            return;

        // Holster first, then hold, so a crosshair two guns share gets hidden and then shown again
        if (HeldGun != null)
            SetHeld(HeldGun, false);

        HeldSlot = slot;
        HeldGun = guns[slot];
        SetHeld(HeldGun, true);

        if (overheatHUD != null)
            overheatHUD.SetSource(HeldGun.GetComponent<WeaponOverheat>());

        Switched?.Invoke(HeldGun);
    }

    // Start, not Awake: every archetype has finished its own Awake (which shows its crosshair) by now
    private void Start()
    {
        foreach (Gun gun in guns)
        {
            SetHeld(gun, false);
        }
        SwitchTo(startingSlot);
    }

    private void OnEnable()
    {
        foreach (InputActionReference slotAction in slotActions)
        {
            EnableAction(slotAction);
        }
        EnableAction(previousAction);
        EnableAction(nextAction);

        if (HeldGun != null) // raising the gun again after this component was disabled
            SetArchetypeActive(HeldGun, true);
    }

    private void OnDisable()
    {
        if (HeldGun != null) // lowered: the held gun can't fire and its crosshair hides
            SetArchetypeActive(HeldGun, false);
    }

    private void Update()
    {
        bool isPaused = Time.timeScale <= 0f;
        if (isPaused)
            return;

        for (int slot = 0; slot < slotActions.Length; slot++)
        {
            if (WasPressed(slotActions[slot]))
            {
                SwitchTo(slot);
                return;
            }
        }

        if (WasPressed(nextAction))
            SwitchTo((HeldSlot + 1) % guns.Length);
        else if (WasPressed(previousAction))
            SwitchTo((HeldSlot - 1 + guns.Length) % guns.Length);
    }

    private void SetHeld(Gun gun, bool isHeld)
    {
        SetArchetypeActive(gun, isHeld);

        foreach (Renderer gunRenderer in gun.GetComponentsInChildren<Renderer>())
        {
            gunRenderer.enabled = isHeld;
        }

        WeaponOverheat overheat = gun.GetComponent<WeaponOverheat>();
        if (overheat != null)
            overheat.IsHeld = isHeld;
    }

    private void SetArchetypeActive(Gun gun, bool isActive)
    {
        FireArchetype archetype = gun.GetComponent<FireArchetype>();
        if (archetype != null)
            archetype.enabled = isActive;
    }

    private static bool WasPressed(InputActionReference actionReference)
    {
        return actionReference != null && actionReference.action.WasPressedThisFrame();
    }

    private static void EnableAction(InputActionReference actionReference)
    {
        if (actionReference != null)
            actionReference.action.Enable();
    }
}