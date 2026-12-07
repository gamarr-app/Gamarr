using System.Linq;
using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using Gamarr.Http;
using Gamarr.Http.REST.Attributes;

namespace Gamarr.Api.V3.Config
{
    [V3ApiController("config/ui")]
    public class UiConfigController : ConfigController<UiConfigResource>
    {
        private readonly IConfigFileProvider _configFileProvider;

        public UiConfigController(IConfigFileProvider configFileProvider, IConfigService configService)
            : base(configService)
        {
            _configFileProvider = configFileProvider;

            SharedValidator.RuleFor(c => c.GameInfoLanguage)
                .Must(value => value == Language.Original.Id || value > 0)
                .WithMessage("The Game Info Language value must be -2 or greater than 0.");

            SharedValidator.RuleFor(c => c.GameInfoLanguage)
                .Must(value => Language.All.Any(o => o.Id == value))
                .WithMessage("Invalid Game Info Language ID");

            SharedValidator.RuleFor(c => c.UILanguage)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The UI Language value cannot be less than 1");

            SharedValidator.RuleFor(c => c.UILanguage)
                .Must(value => Language.All.Any(o => o.Id == value))
                .WithMessage("Invalid UI Language ID");
        }

        [RestPutById]
        public override ActionResult<UiConfigResource> SaveConfig([FromBody] UiConfigResource resource)
        {
            var dictionary = resource.GetType()
                                     .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                                     .ToDictionary(prop => prop.Name, prop => prop.GetValue(resource, null));

            _configFileProvider.SaveConfigDictionary(dictionary);
            _configService.SaveConfigDictionary(dictionary);

            return Accepted(resource.Id);
        }

        protected override UiConfigResource ToResource(IConfigService model)
        {
            return UiConfigResourceMapper.ToResource(_configFileProvider, model);
        }
    }
}
