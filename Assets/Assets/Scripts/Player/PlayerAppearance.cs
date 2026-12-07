using UnityEngine;
using Unity.Netcode;
//        (*0*)

[DisallowMultipleComponent]
public class PlayerAppearance : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //sprite renderers
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer faceRenderer;
    //available body + face sprites
    [SerializeField] private Sprite[] bodySprites;
    [SerializeField] private Sprite[] faceSprites;

    #endregion

    #region network variables

    //all clients can read but only the server can modify these
    private readonly NetworkVariable<int> bodyIndex = new(0);
    private readonly NetworkVariable<int> faceIndex = new(0);

    #endregion

    #region public properties

    public int BodyIndex => bodyIndex.Value;
    public int FaceIndex => faceIndex.Value;

    #endregion




    //////// now the rest of the code ////////////////////

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //subscribes to any changes in the players visuals
        bodyIndex.OnValueChanged += OnBodyChanged;
        faceIndex.OnValueChanged += OnFaceChanged;
        //applies the current visuals when spawning + handles clients joining a session
        ApplyBody(bodyIndex.Value);
        ApplyFace(faceIndex.Value);
    }

    public override void OnNetworkDespawn()
    {
        //unsubscribe to avoid multiple callbacks + stale subscriptions
        bodyIndex.OnValueChanged -= OnBodyChanged;
        faceIndex.OnValueChanged -= OnFaceChanged;
    }

    #endregion

    #region visual callbacks

    private void OnBodyChanged(int previousIndex, int newIndex)
    {
        ApplyBody(newIndex);
    }

    private void OnFaceChanged(int previousIndex, int newIndex)
    {
        ApplyFace(newIndex);
    }

    #endregion

    #region applying players visuals

    private void ApplyBody(int index)
    {
        //checks the renderer + selected sprite before applying
        if (bodyRenderer != null && IsValidSprite(bodySprites, index))
        {
            bodyRenderer.sprite = bodySprites[index];
        }
    }

    private void ApplyFace(int index)
    {
        if (faceRenderer != null && IsValidSprite(faceSprites, index))
        {
            faceRenderer.sprite = faceSprites[index];
        }
    }

    #endregion

    #region sprites validation

    private static bool IsValidSprite(Sprite[] sprites, int index)
    {
        //prevents invalid array access + missing sprite refs
        return sprites != null && index >= 0 && index < sprites.Length && sprites[index] != null;
    }

    #endregion

    #region restoring player visua;

    public void RestoreAppearance(int selectedBody, int selectedFace)
    {
        //only the server can restore the networked visual
        if (!IsSpawned || !IsServer)
            return;
        //validates the selected indexes OR defaults to 0
        bodyIndex.Value = IsValidSprite(bodySprites, selectedBody) ? selectedBody : 0;
        faceIndex.Value = IsValidSprite(faceSprites, selectedFace) ? selectedFace : 0;
    }

    #endregion
}