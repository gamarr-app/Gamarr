using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NzbDrone.Common.Extensions;

namespace Gamarr.Api.V3
{
    internal static class ProviderImplementationCheck
    {
        // Every route that builds a definition from a request body comes through here, including the
        // [SkipValidation] ones, so this is the one place that rejects a body naming an implementation or
        // contract this build does not have (or pairs them wrongly) before it can reach the schema reader.
        public static void Validate<T>(ProviderResource<T> providerResource, Type contract)
        {
            var failures = new List<ValidationFailure>();

            if (contract == null)
            {
                failures.Add(new ValidationFailure("Implementation", "Unknown implementation"));
            }
            else if (!contract.Name.EqualsIgnoreCase(providerResource.ConfigContract))
            {
                failures.Add(new ValidationFailure("ConfigContract", $"Should be {contract.Name} for {providerResource.Implementation}"));
            }

            if (providerResource.Fields == null)
            {
                failures.Add(new ValidationFailure("Fields", "'Fields' must not be empty."));
            }

            if (failures.Any())
            {
                throw new ValidationException(failures);
            }
        }
    }
}
