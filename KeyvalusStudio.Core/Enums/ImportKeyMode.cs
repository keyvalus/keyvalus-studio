namespace KeyvalusStudio.Core.Enums;

/// <summary>What an import does with a key that already exists.</summary>
public enum ImportKeyMode
{
    /// <summary>Leave the existing key alone.</summary>
    Skip,

    /// <summary>Delete the existing key first, then write the imported one (in one transaction).</summary>
    Replace,

    /// <summary>Add the imported values to the existing key.</summary>
    Merge
}
