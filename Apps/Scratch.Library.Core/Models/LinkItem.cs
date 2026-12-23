namespace Scratch.Library.Models;

public class LinkItem
{
    public string Rel { get; set; } = "";
    public string Href { get; set; } = "";
    public string Type { get; set; } = "";
    public string? Title { get; set; }
    public string? Hash { get; set; }
}