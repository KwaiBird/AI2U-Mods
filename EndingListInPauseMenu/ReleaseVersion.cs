namespace AI2U.EndingListInPauseMenu
{
    internal static class ReleaseVersion
    {
        internal const string LoaderVersion = "1.0.0";
        internal static string Label => System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(ReleaseVersion).Assembly)
            ?.InformationalVersion ?? "1.0";
    }
}
