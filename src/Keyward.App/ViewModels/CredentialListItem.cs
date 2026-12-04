using CommunityToolkit.Mvvm.ComponentModel;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Presentation wrapper around a vault entry.</summary>
public sealed partial class CredentialListItem : ObservableObject
{
    public CredentialListItem(CredentialEntry entry, PasswordStrengthResult strengthResult)
    {
        Entry = entry;
        strength = strengthResult;
    }

    public CredentialEntry Entry { get; }

    [ObservableProperty]
    private PasswordStrengthResult strength;

    public Guid Id => Entry.Id;

    public string Title => string.IsNullOrWhiteSpace(Entry.Secret.Title)
        ? Entry.Secret.Username
        : Entry.Secret.Title;

    public string Username => Entry.Secret.Username;

    public string Url => Entry.Secret.Url;

    public string Notes => Entry.Secret.Notes;

    public bool IsFavorite => Entry.IsFavorite;

    public DateTimeOffset UpdatedAt => Entry.UpdatedAt;

    /// <summary>Up to two letters used by the avatar badge in the list.</summary>
    public string Initials
    {
        get
        {
            string source = Title.Trim();
            if (source.Length == 0)
            {
                return "?";
            }

            string[] parts = source.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2
                ? string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[1][0]))
                : char.ToUpperInvariant(source[0]).ToString();
        }
    }

    public bool Matches(string query) =>
        string.IsNullOrWhiteSpace(query)
        || Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Username.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Url.Contains(query, StringComparison.OrdinalIgnoreCase);

    public void Refresh()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Username));
        OnPropertyChanged(nameof(Url));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(UpdatedAt));
        OnPropertyChanged(nameof(Initials));
    }
}
