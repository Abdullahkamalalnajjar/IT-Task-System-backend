namespace ItTaskSystem.Infrastructure.Common;

public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>Public URL of the web client; used to build links in emails.</summary>
    public string FrontendUrl { get; set; } = "http://localhost:3000";

    /// <summary>IANA time zone that decides what "today" means for dashboards and reports.</summary>
    public string TimeZone { get; set; } = "Africa/Cairo";

    /// <summary>Folder for uploaded attachments; relative paths are resolved against the content root.</summary>
    public string UploadsPath { get; set; } = "App_Data/uploads";
}
