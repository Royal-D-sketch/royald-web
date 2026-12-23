namespace RoyalD.Web.Services
{
    public static class ConcurrentLoginHelper
    {
        /// <summary>
        /// All accounts are enforced to 1 active device at a time for auditability and security.
        /// </summary>
        public static bool IsAllowed(string? username) => false;
    }
}
