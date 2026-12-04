namespace Scratch.Library.Models;

public sealed record Book(
    string Key,
    string LicenseId,
    string Provider,
    string Title,
    string? Publisher = null,
    string? Authors = null,
    string? CoverFileName = null,
    string? PassphraseHint = null,
    bool Downloaded = false,
    string? MetadataWarning = null,
    string? ManualGroup = null);