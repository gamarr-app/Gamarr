using System;
using System.Linq;
using System.Text.RegularExpressions;
using FluentValidation;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.Validation
{
    public static class RuleBuilderExtensions
    {
        private static readonly Regex HostRegex = new Regex("^[-_a-z0-9.]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static IRuleBuilderOptions<T, int> ValidId<T>(this IRuleBuilder<T, int> ruleBuilder)
        {
            return ruleBuilder.GreaterThan(0);
        }

        public static IRuleBuilderOptions<T, int> IsZero<T>(this IRuleBuilder<T, int> ruleBuilder)
        {
            return ruleBuilder.Equal(0);
        }

        public static IRuleBuilderOptions<T, string> HaveHttpProtocol<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder.Matches("^https?://", RegexOptions.IgnoreCase).WithMessage("must start with http:// or https://");
        }

        public static IRuleBuilderOptions<T, string> ValidHost<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            ruleBuilder.NotEmpty();

            return ruleBuilder.Must(IsValidHost).WithMessage("must be valid Host without http://");
        }

        private static bool IsValidHost(string host)
        {
            if (host.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (HostRegex.IsMatch(host))
            {
                // Allowed characters can still be a malformed host, such as 192.168.1..5,
                // which HttpUri refuses to parse when the provider is used.
                return Uri.TryCreate($"http://{host}", UriKind.Absolute, out _);
            }

            var address = host.FromUrlHost();

            if (!address.IsValidIpAddress())
            {
                return false;
            }

            // An IPv6 literal is only usable in a URL when it is bracketed, so accept
            // the bracketed form; brackets around anything else are not a valid host.
            return address == host || address.Contains(':');
        }

        public static IRuleBuilderOptions<T, string> ValidHosts<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder.Must(x =>
                              {
                                  var hosts = AllowedHostsParser.Parse(x);

                                  return hosts.Any() && hosts.All(AllowedHostsParser.IsValidHost);
                              })
                              .WithMessage("Must be a comma separated list of host names or IP addresses only, without a protocol or port")
                              .Must(x => !AllowedHostsParser.Parse(x).Any(AllowedHostsParser.IsBindAddress))
                              .WithMessage("0.0.0.0 and [::] are not host names, leave empty to allow all hosts");
        }

        public static IRuleBuilderOptions<T, string> ValidRootUrl<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            ruleBuilder.NotEmpty();

            return ruleBuilder.Must(x => x.IsValidUrl() && x.StartsWith("http", StringComparison.InvariantCultureIgnoreCase)).WithMessage("must be valid URL that starts with http(s)://");
        }

        public static IRuleBuilderOptions<T, string> ValidUrlBase<T>(this IRuleBuilder<T, string> ruleBuilder, string example = "/gamarr")
        {
            return ruleBuilder.Matches(@"^(?!\/?https?://[-_a-z0-9.]+)", RegexOptions.IgnoreCase).WithMessage($"Must be a valid URL path (ie: '{example}')");
        }

        public static IRuleBuilderOptions<T, int> ValidPort<T>(this IRuleBuilder<T, int> ruleBuilder)
        {
            return ruleBuilder.InclusiveBetween(1, 65535)
                              .Must(x =>
                              {
                                  if (x <= 1024)
                                  {
                                      if (x == 80 || x == 443)
                                      {
                                          return true;
                                      }

                                      return false;
                                  }

                                  return true;
                              });
        }

        public static IRuleBuilderOptions<T, TProp> AsWarning<T, TProp>(this IRuleBuilderOptions<T, TProp> ruleBuilder)
        {
            return ruleBuilder.WithState(v => NzbDroneValidationState.Warning);
        }

        public static IRuleBuilderOptions<T, string> ContainsGamarr<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            ruleBuilder.NotEmpty();
            return ruleBuilder.Matches("gamarr", RegexOptions.IgnoreCase).WithMessage("Must contain Gamarr");
        }

        public static IRuleBuilderOptions<T, string> ValidParsedStringRange<T>(this IRuleBuilder<T, string> ruleBuilder, int minValue, int maxValue)
        {
            return ruleBuilder.Must(x =>
            {
                if (int.TryParse(x, out var value))
                {
                    return value >= minValue && value <= maxValue;
                }

                return false;
            }).WithMessage($"Must be greater than or equal to '{minValue}' and less than or equal to '{maxValue}'");
        }
    }
}
