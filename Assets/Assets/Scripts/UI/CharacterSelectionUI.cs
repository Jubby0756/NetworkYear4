using UnityEngine;
using UnityEngine.UI;
using TMPro;
//           :3

[DisallowMultipleComponent]
public class CharacterSelectionUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //manager ref
    [SerializeField] private NetworkGameManager gameManager;
    //preview images
    [SerializeField] private Image bodyPreview;
    [SerializeField] private Image facePreview;
    //available body + face sprites
    [SerializeField] private Sprite[] bodySprites;
    [SerializeField] private Sprite[] faceSprites;
    //labels
    [SerializeField] private TMP_Text bodyLabel;
    [SerializeField] private TMP_Text faceLabel;
    //currently selected body + face indexes
    private int bodyIndex;
    private int faceIndex;

    #endregion






    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Start()
    {
        //restores any previously selected visuals
        if (gameManager != null)
        {
            bodyIndex = gameManager.SelectedBodyIndex;
            faceIndex = gameManager.SelectedFaceIndex;
        }

        RefreshBodyPreview();
        RefreshFacePreview();
        SaveSelection();
    }

    #endregion

    #region ui button callbacks

    public void NextBody()
    {
        ChangeBody(1);
    }

    public void PreviousBody()
    {
        ChangeBody(-1);
    }

    public void NextFace()
    {
        ChangeFace(1);
    }

    public void PreviousFace()
    {
        ChangeFace(-1);
    }

    #endregion

    #region changing the characters selection

    private void ChangeBody(int direction)
    {
        if (bodySprites == null || bodySprites.Length == 0)
            return;
        bodyIndex = WrapIndex(bodyIndex + direction, bodySprites.Length);

        //only refreshs the body instead of the entire preview
        RefreshBodyPreview();
        SaveSelection();
    }

    private void ChangeFace(int direction)
    {
        if (faceSprites == null || faceSprites.Length == 0)
            return;
        faceIndex = WrapIndex(faceIndex + direction, faceSprites.Length);

        //only refreshs the face
        RefreshFacePreview();
        SaveSelection();
    }

    private static int WrapIndex(int index, int count)
    {
        //loops back to the start/end of the array (ALSO handles - indexs)
        return (index % count + count) % count;
    }

    #endregion

    #region refreshing character previews

    private void RefreshBodyPreview()
    {
        if (bodySprites == null || bodySprites.Length == 0)
            return;
        bodyIndex = WrapIndex(bodyIndex, bodySprites.Length);

        //cache the selected sprite for the preview plus the label
        Sprite selectedBodySprite = bodySprites[bodyIndex];

        if (bodyPreview != null)
        {
            bodyPreview.sprite = selectedBodySprite;
        }

        if (bodyLabel != null)
        {
            //removes not needed parts of the sprites asset name
            bodyLabel.text = selectedBodySprite != null ? selectedBodySprite.name.Replace("_body_squircle", "").ToUpperInvariant() : "Unknown";
        }
    }

    private void RefreshFacePreview()
    {
        if (faceSprites == null || faceSprites.Length == 0)
            return;
        faceIndex = WrapIndex(faceIndex, faceSprites.Length);

        if (facePreview != null)
        {
            facePreview.sprite = faceSprites[faceIndex];
        }

        //displays current face + total available faces
        if (faceLabel != null)
        {
            faceLabel.text = $"Face {faceIndex + 1}/{faceSprites.Length}";
        }
    }

    #endregion

    #region saving selection

    private void SaveSelection()
    {
        if (bodySprites == null || bodySprites.Length == 0 || faceSprites == null || faceSprites.Length == 0)
            return;

        //stores local selection for when the player connects to the game
        if (gameManager != null)
        {
            gameManager.SetSelectedAppearance(bodyIndex, faceIndex);
        }
    }

    #endregion
}