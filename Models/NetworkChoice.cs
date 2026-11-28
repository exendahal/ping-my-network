namespace PingMyNetwork.Models
{
    /// <summary>
    /// A remembered network offered as a match for a new access point.
    /// </summary>
    /// <param name="Id">The network id.</param>
    /// <param name="Description">A short description, e.g. "12 devices, last scanned 3 Oct".</param>
    public sealed record NetworkChoice(string Id, string Description);
}
