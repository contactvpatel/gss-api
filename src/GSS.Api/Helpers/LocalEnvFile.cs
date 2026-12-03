using System.Reflection;
using dotenv.net;

namespace GSS.Api.Helpers;

/// <summary>
/// Local secrets in the git-ignored <c>.env</c> (template: <c>.env.example</c>), the same file Docker Compose reads.
/// Found from the working directory up to the repository root. Real environment variables always win.
/// </summary>
public static class LocalEnvFile
{
    /// <summary>The file name, at the repository root.</summary>
    public const string FileName = ".env";

    // The search stops at the repository root, so a stray .env in a parent folder is never read.
    private const string RepositoryRootMarker = "GSS.slnx";

    /// <summary>
    /// Loads the file into the process environment when the API is the entry assembly (never under a test host).
    /// Returns the loaded path, or null.
    /// </summary>
    public static string? LoadForApi()
    {
        if (Assembly.GetEntryAssembly() != typeof(LocalEnvFile).Assembly)
        {
            return null;
        }

        string? path = Find(Directory.GetCurrentDirectory());
        if (path is not null)
        {
            // Never overwrite a real environment variable. Inline comments off: a '#' inside a password is part of the value.
            DotEnv.Load(new DotEnvOptions(ignoreExceptions: false, envFilePaths: [path], overwriteExistingVars: false, supportInlineComments: false));
        }

        return path;
    }

    /// <summary>The nearest file from <paramref name="startDirectory"/> up to the repository root, or null.</summary>
    public static string? Find(string startDirectory)
    {
        for (DirectoryInfo? directory = new(startDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, FileName);
            if (File.Exists(path))
            {
                return path;
            }

            if (File.Exists(Path.Combine(directory.FullName, RepositoryRootMarker)))
            {
                return null;
            }
        }

        return null;
    }
}
