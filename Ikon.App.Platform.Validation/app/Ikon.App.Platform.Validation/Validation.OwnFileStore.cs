#if VALIDATION_S3_FILES
// Keeps the app's files in S3 or MinIO when APP_FILES_IN_S3 is 1. It is compiled only when VALIDATION_S3_FILES is
// defined, because it needs two things the app does not have: S3FileStore.cs from the Standalone Kit's folder
// samples/s3-store, copied beside this file, and the package AWSSDK.S3 in the version the sample's README names. With
// both added, define VALIDATION_S3_FILES in app/Directory.Build.props
public partial class Validation
{
    // A primary constructor has no body, so a field initializer passes the stores while the constructor runs
#pragma warning disable CS0414
    private readonly bool _filesInS3 = UseS3Files(app);
#pragma warning restore CS0414

    private static bool UseS3Files(IApp<SessionIdentity, ClientParams> app)
    {
        if (Environment.GetEnvironmentVariable("APP_FILES_IN_S3") != "1")
        {
            return false;
        }

        app.UseStorage(AssetClass.CloudFilePrivate, new S3FileStore(AssetClass.CloudFilePrivate));
        app.UseStorage(AssetClass.CloudFilePublic, new S3FileStore(AssetClass.CloudFilePublic));
        return true;
    }
}
#endif
