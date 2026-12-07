using UnityEngine;
using Unity.Netcode;
//       {^^}         

public class AimCursor : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //generates cursor texture
    private Texture2D crosshairTexture;
    //current cursor state
    private bool crosshairActive;

    #endregion

    #region constants

    //crosshair dimensions + centre pos
    private const int TextureSize = 32;
    private const int Centre = TextureSize / 2;
    //controls size + bigness of the crosshair
    private const int InnerDistance = 4;
    private const int OuterDistance = 12;
    private const int OutlineThickness = 2;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        CreateCrosshair();
    }

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //only display crosshair whilst connected
        bool shouldShowCrosshair = manager != null && manager.IsConnectedClient;
        SetCrosshairActive(shouldShowCrosshair);
    }

    private void OnDisable()
    {
        //restores default cursor if the component disabled
        SetCrosshairActive(false);
    }

    private void OnDestroy()
    {
        SetCrosshairActive(false);

        //cleanups generated texture to avoid leaving it in memory
        if (crosshairTexture != null)
        {
            Destroy(crosshairTexture);
        }
    }

    #endregion

    #region creating the crosshair

    private void CreateCrosshair()
    {
        crosshairTexture = new Texture2D(
                           TextureSize,
                           TextureSize,
                           TextureFormat.RGBA32,
                           false);

        //keeps pixel edges sharp :)
        crosshairTexture.filterMode = FilterMode.Point;
        crosshairTexture.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[TextureSize * TextureSize];
        //makes each pixel based on its position to the centre
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                pixels[y * TextureSize + x] = GetPixelColour(x, y);
            }
        }

        //apply all the pixels at once instead of individual texture calls
        crosshairTexture.SetPixels32(pixels);
        crosshairTexture.Apply();
    }

    private Color32 GetPixelColour(int x, int y)
    {
        //distances from the centre of the texture
        int dx = Mathf.Abs(x - Centre);
        int dy = Mathf.Abs(y - Centre);
        int distanceFronCentre = Mathf.Max(dx, dy);
        int diagonalOffset = Mathf.Abs(dx - dy);
        //leave the centre + outer edges transparent 
        if (distanceFronCentre < InnerDistance ||
            distanceFronCentre > OuterDistance)
        {
            return Color.clear;
        }

        //white centre line of the crosshair
        if (diagonalOffset == 0)
            return Color.white;

        //black outline
        if (diagonalOffset <= OutlineThickness)
            return Color.black;
        return Color.clear;
    }

    #endregion

    #region set crosshair active

    private void SetCrosshairActive(bool isActive)
    {
        //only update the cursor if the state is dif
        if (crosshairActive == isActive)
            return;
        if (isActive && crosshairTexture == null)
            return;

        crosshairActive = isActive;

        if (isActive)
        {
            //centre the cursor hotspot on the crosshair
            Cursor.SetCursor(crosshairTexture, new Vector2(Centre, Centre), CursorMode.Auto);
        }
        else
        {
            //restores default cursor
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }
    }

    #endregion
}