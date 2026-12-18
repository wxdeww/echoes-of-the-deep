using UnityEngine;

public enum ScannableKind
{
    LoreArtifact,
    Crystal,
    Obelisk
}

public class ScannableTarget : MonoBehaviour
{
    [SerializeField] private string targetTitle = "Древний артефакт";
    [TextArea(2, 4)]
    [SerializeField] private string scanDescription = "Обнаружена аномалия неизвестного происхождения.";
    [SerializeField] private ScannableKind kind = ScannableKind.LoreArtifact;

    public string TargetTitle => targetTitle;
    public string ScanDescription => scanDescription;
    public ScannableKind Kind => kind;
    public bool IsScanned { get; private set; }

    public void MarkScanned()
    {
        IsScanned = true;
    }
}