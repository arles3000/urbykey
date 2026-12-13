using UrbiKey.Cli;

namespace UrbiKey.Tests;

public class CloudFoldersTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] vars) =>
        name => vars.Where(v => v.Name == name).Select(v => v.Value).FirstOrDefault();

    [Fact]
    public void Folder_inside_the_OneDrive_variable_is_cloud()
    {
        var env = Env(("OneDrive", @"C:\Users\ana\Cosas"));

        Assert.Equal("OneDrive", CloudFolders.ServiceFor(@"C:\Users\ana\Cosas\Documentos\UrbiKey", env));
    }

    [Fact]
    public void Similar_name_next_to_the_OneDrive_folder_is_local()
    {
        var env = Env(("OneDrive", @"C:\Users\ana\Cosas"));

        Assert.Null(CloudFolders.ServiceFor(@"C:\Users\ana\CosasViejas\UrbiKey", env));
    }

    [Theory]
    [InlineData(@"C:\Users\ana\OneDrive\Documentos\UrbiKey", "OneDrive")]
    [InlineData(@"C:\Users\ana\OneDrive - Empresa\UrbiKey", "OneDrive")]
    [InlineData(@"C:\Users\ana\Dropbox\UrbiKey", "Dropbox")]
    [InlineData(@"G:\Mi unidad\UrbiKey", "Google Drive")]
    [InlineData(@"C:\Users\ana\iCloudDrive\UrbiKey", "iCloud")]
    public void Known_cloud_folders_are_found_without_variables(string path, string service) =>
        Assert.Equal(service, CloudFolders.ServiceFor(path, Env()));

    [Theory]
    [InlineData(@"C:\Users\ana\Documents\UrbiKey")]
    [InlineData(@"E:\UrbiKey")]
    [InlineData(@"C:\Users\ana\OneDriveViejo\UrbiKey")]
    [InlineData("")]
    [InlineData(null)]
    public void Local_or_empty_paths_are_not_cloud(string? path) =>
        Assert.Null(CloudFolders.ServiceFor(path, Env()));

    [Fact]
    public void Warning_when_vault_and_keyfile_go_to_the_cloud()
    {
        var env = Env(("OneDrive", @"C:\Users\ana\OneDrive"));

        var warning = CloudFolders.Warning(@"C:\Users\ana\OneDrive\UrbiKey\urbi.keys", @"C:\Users\ana\OneDrive\UrbiKey\urbi.keyfile", env);

        Assert.Contains("bóveda y tu archivo llave", warning);
    }

    [Fact]
    public void Warning_for_each_file_and_none_when_both_are_local()
    {
        var env = Env(("OneDrive", @"C:\Users\ana\OneDrive"));

        Assert.Contains("Tu bóveda está", CloudFolders.Warning(@"C:\Users\ana\OneDrive\urbi.keys", @"E:\UrbiKey\urbi.keyfile", env));
        Assert.Contains("Tu archivo llave está", CloudFolders.Warning(@"D:\UrbiKey\urbi.keys", @"C:\Users\ana\OneDrive\urbi.keyfile", env));
        Assert.Null(CloudFolders.Warning(@"D:\UrbiKey\urbi.keys", null, env));
    }
}
