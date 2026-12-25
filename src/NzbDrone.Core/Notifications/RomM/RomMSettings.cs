using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.RomM
{
    public class RomMSettingsValidator : AbstractValidator<RomMSettings>
    {
        public RomMSettingsValidator()
        {
            RuleFor(c => c.Host).ValidHost();
            RuleFor(c => c.UrlBase).ValidUrlBase();
            RuleFor(c => c.AccessToken).NotEmpty();
        }
    }

    public class RomMSettings : NotificationSettingsBase<RomMSettings>
    {
        private static readonly RomMSettingsValidator Validator = new ();

        public RomMSettings()
        {
            Port = 8080;
            UpdateLibrary = true;
        }

        [FieldDefinition(0, Label = "Host")]
        public string Host { get; set; }

        [FieldDefinition(1, Label = "Port")]
        public int Port { get; set; }

        [FieldDefinition(2, Label = "UseSsl", Type = FieldType.Checkbox, HelpText = "NotificationsSettingsUseSslHelpText")]
        [FieldToken(TokenField.HelpText, "UseSsl", "serviceName", "RomM")]
        public bool UseSsl { get; set; }

        [FieldDefinition(3, Label = "UrlBase", Type = FieldType.Textbox, HelpText = "ConnectionSettingsUrlBaseHelpText")]
        [FieldToken(TokenField.HelpText, "UrlBase", "connectionName", "RomM")]
        [FieldToken(TokenField.HelpText, "UrlBase", "url", "http://[host]:[port]/[urlBase]/api")]
        public string UrlBase { get; set; }

        [FieldDefinition(4, Label = "NotificationsRomMSettingsAccessToken", Privacy = PrivacyLevel.ApiKey, HelpText = "NotificationsRomMSettingsAccessTokenHelpText")]
        public string AccessToken { get; set; }

        [FieldDefinition(5, Label = "NotificationsSettingsUpdateLibrary", Type = FieldType.Checkbox, HelpText = "NotificationsRomMSettingsUpdateLibraryHelpText")]
        public bool UpdateLibrary { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
