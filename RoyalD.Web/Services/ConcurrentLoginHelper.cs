namespace RoyalD.Web.Services
{
    public static class ConcurrentLoginHelper
    {
        private static readonly HashSet<string> AllowedUsernames = new(StringComparer.OrdinalIgnoreCase)
        {
            "MTRD",
            "sale"
        };

        /// <summary>
        /// Checks whether the given username is allowed to log in on multiple devices simultaneously.
        /// </summary>
        public static bool IsAllowed(string? username)
        {
            return !string.IsNullOrWhiteSpace(username) && AllowedUsernames.Contains(username.Trim());
        }
    }
}
