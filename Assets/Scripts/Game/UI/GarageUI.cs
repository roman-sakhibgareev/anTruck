using UnityEngine;
using UnityEngine.UI;

// The garage, opened with E inside the hangar. Every truck upgrade (weapons, platforms, wheels,
// armor, bed, chassis) is done in the 3D view (GarageView: preview first, then buy). This class
// opens / closes it and owns the base window ("База" button): repair and restore walls, gate,
// towers and the garage building) and every base upgrade (BaseWindow). The
// game keeps running while the garage is open (the truck just stands still).
public class GarageUI : MonoBehaviour
{
    public GameManager game;
    public BaseController baseController;
    public PartCatalog catalog;

    TruckEntity Truck => game.LocalTruck;

    GarageView view;
    BaseWindow baseWindow;

    public bool IsOpen => view != null && view.IsOpen;
    public bool BaseWindowOpen => baseWindow != null && baseWindow.IsOpen;
    public GarageView View => view;

    void Awake()
    {
        view = gameObject.AddComponent<GarageView>();
        view.game = game;
        view.catalog = catalog;
        view.BaseRequested = () => { if (view.AmmoOnly) return; view.CancelPreview(); if (baseWindow.IsOpen) baseWindow.Close(); else baseWindow.Open(); };
        view.CloseRequested = Close;
        view.SlotRequested = () => { if (view.AmmoOnly) return; Close(); SlotMachine.OpenFromGarage(); };
        BuildBaseWindow();
        baseWindow.Close();
    }

    // Opening / closing with E arrives as the truck's Interact action (GameManager).
    void Update()
    {
        if (!IsOpen) return;
        bool outpostShop = view.AmmoOnly && TownSystem.AtOutpost(Truck.transform.position);
        if (!Truck.InGarage && !TestPolygon.Contains(Truck.transform.position) && !outpostShop) Close();
        else if (BaseWindowOpen) baseWindow.Refresh();
    }

    public void Open() => Open(false);

    // Outpost (TOWNS.md): the garage with only the ammo belts.
    public void OpenAmmoShop() => Open(true);

    void Open(bool ammoOnly)
    {
        if (game.LocalTruck.State.convoyEscaping) return;
        if (IsOpen) return;
        view.cameraFollow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        view.Open(ammoOnly);
        game.SetDrivingEnabled(false);
    }

    public void Close()
    {
        baseWindow.Close();
        if (!IsOpen) return;
        view.Close();
        game.SetDrivingEnabled(true);
    }

    // Esc: the base window first, then the garage.
    public void Back()
    {
        if (baseWindow.Previewing) baseWindow.EndPreview();
        else if (BaseWindowOpen) baseWindow.Close();
        else Close();
    }

    // Undoes a garage preview (before saves: only bought parts are ever saved).
    public void CancelPreview()
    {
        if (view != null) view.CancelPreview();
        if (baseWindow != null) baseWindow.EndPreview();
    }

    // ---------- Base window ----------

    void BuildBaseWindow()
    {
        var root = UIFactory.Canvas("GarageBaseCanvas", transform, 7);
        baseWindow = new BaseWindow(root, game, baseController, view, () => baseWindow.Close());
        baseWindow.LeaveForMap = Close;   // "На карте": leave the garage entirely, the big map is hidden while it is open
        baseWindow.View = new BaseView(root, baseWindow, baseController, view);
    }
}
