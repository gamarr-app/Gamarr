using FluentValidation;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.VirusScanning;
using NzbDrone.Core.Validation;
using NzbDrone.Core.Validation.Paths;
using Gamarr.Http;

namespace Gamarr.Api.V3.Config
{
    [V3ApiController("config/mediamanagement")]
    public class MediaManagementConfigController : ConfigController<MediaManagementConfigResource>
    {
        private readonly IVirusScannerService _virusScannerService;

        public MediaManagementConfigController(IConfigService configService,
                                           IVirusScannerService virusScannerService,
                                           PathExistsValidator pathExistsValidator,
                                           FolderChmodValidator folderChmodValidator,
                                           FolderWritableValidator folderWritableValidator,
                                           GamePathValidator gamePathValidator,
                                           StartupFolderValidator startupFolderValidator,
                                           SystemFolderValidator systemFolderValidator,
                                           RootFolderAncestorValidator rootFolderAncestorValidator,
                                           RootFolderValidator rootFolderValidator)
            : base(configService)
        {
            _virusScannerService = virusScannerService;

            SharedValidator.RuleFor(c => c.RecycleBinCleanupDays).GreaterThanOrEqualTo(0);
            SharedValidator.RuleFor(c => c.ChmodFolder).SetValidator(folderChmodValidator).When(c => !string.IsNullOrEmpty(c.ChmodFolder) && (OsInfo.IsLinux || OsInfo.IsOsx));

            SharedValidator.RuleFor(c => c.RecycleBin).IsValidPath()
                                                      .SetPathValidator(folderWritableValidator)
                                                      .SetPathValidator(rootFolderValidator)
                                                      .SetPathValidator(pathExistsValidator)
                                                      .SetPathValidator(rootFolderAncestorValidator)
                                                      .SetPathValidator(startupFolderValidator)
                                                      .SetPathValidator(systemFolderValidator)
                                                      .Must(path => gamePathValidator.Validate(path, 0))
                                                      .WithMessage("Path is a game path")
                                                      .When(c => !string.IsNullOrWhiteSpace(c.RecycleBin));

            SharedValidator.RuleFor(c => c.ScriptImportPath).IsValidPath().When(c => c.UseScriptImport);

            SharedValidator.RuleFor(c => c.MinimumFreeSpaceWhenImporting).GreaterThanOrEqualTo(100);

            SharedValidator.RuleFor(c => c.UserIgnoredExtensions).Custom((setting, context) =>
            {
                foreach (var error in IgnoredExtensionMatcher.Parse(setting).Errors)
                {
                    context.AddFailure($"Invalid ignored extension {error}");
                }
            });
        }

        protected override MediaManagementConfigResource ToResource(IConfigService model)
        {
            var resource = MediaManagementConfigResourceMapper.ToResource(model);
            resource.DetectedVirusScannerPath = _virusScannerService.DetectedScannerPath;
            return resource;
        }
    }
}
