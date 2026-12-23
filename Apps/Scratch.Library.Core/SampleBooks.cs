using System.Security.Cryptography;
using System.Text;
using Scratch.Library.Models;

namespace Scratch.Library;

/// <summary>
/// Made-up books for trying the library without a license file of your own: invented titles, authors and publishers,
/// with no publication behind them. They show how grouping, covers and the layouts behave with a fuller shelf.
/// </summary>
internal static class SampleBooks
{
    public const string Provider = "sample://scratch-library";

    public static bool IsSample(Book book) => book.Provider == Provider;

    public static IReadOnlyList<Book> Create() =>
    [
        Make("lighthouse", "The Lighthouse at Marrow Point", "Ada Fenwick", "Harbour & Pine", "Reading now"),
        Make("engines", "Small Engines of the Heart", "Tomas Reyes", "Northlight Press", null),
        Make("quiet", "A Field Guide to Quiet Places", "Ada Fenwick", "Northlight Press", "Favourites"),
        Make("salt", "Salt, Stone and Starlight", "Priya Raman, Leo Hart", "Harbour & Pine", null),
        Make("clockmaker", "The Clockmaker's Apprentice", "Jun Okada", "Copperleaf Books", "Favourites"),
        Make("train", "Notes from the Last Train", "Mara Lindqvist", "Copperleaf Books", null),
        Make("orchard", "Winter Orchard", "Tomas Reyes", "Harbour & Pine", null),
        Make("rivers", "How Rivers Remember", "Imogen Bell", "Northlight Press", "Reading now"),
        Make("cartographer", "The Cartographer's Daughter", "Leo Hart", "Copperleaf Books", null),
    ];

    private static Book Make(string id, string title, string authors, string publisher, string? group)
    {
        string licenseId = "sample-" + id;
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Provider + "\n" + licenseId)));
        return new Book(key, licenseId, Provider, title, Publisher: publisher, Authors: authors, Downloaded: true,
            ManualGroup: group);
    }
}
