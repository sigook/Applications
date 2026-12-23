using Microsoft.Extensions.Configuration;

namespace Covenant.Api.Utils.Extensions;

public static class ConfigurationExtensions
{
    extension(IConfiguration configuration)
    {
        public string GetAppUrl() => configuration.GetValue<string>("AppUrl");

        public string GetWebClientUrl() => configuration.GetValue<string>("WebClientUrl");

        public string GetFilesBaseUrl() => configuration["FilesConfiguration:FilesPath"];
    }
}
