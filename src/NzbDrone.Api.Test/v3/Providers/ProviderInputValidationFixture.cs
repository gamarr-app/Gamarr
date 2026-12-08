using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using FluentValidation;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Torznab;
using NzbDrone.Test.Common;
using Gamarr.Api.V3.CustomFormats;
using Gamarr.Api.V3.Indexers;
using Gamarr.Http.ClientSchema;

namespace NzbDrone.Api.Test.v3.Providers
{
    [TestFixture]
    public class ProviderInputValidationFixture : TestBase<IndexerController>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IEnumerable<IIndexer>>(new List<IIndexer> { Mocker.Resolve<Torznab>() });
        }

        private static IndexerResource Resource(string implementation, string contract, List<Field> fields)
        {
            return new IndexerResource
            {
                Name = "Test",
                Implementation = implementation,
                ConfigContract = contract,
                Fields = fields
            };
        }

        [Test]
        public void should_reject_unknown_implementation_with_validation_error()
        {
            var ex = Assert.Throws<ValidationException>(() => Subject.CreateProvider(Resource("Nope", "NopeSettings", new List<Field>()), false));

            ex.Errors.Select(e => e.PropertyName).Should().Contain("Implementation");
        }

        [Test]
        public void should_reject_contract_that_is_not_the_implementations_own()
        {
            var ex = Assert.Throws<ValidationException>(() => Subject.CreateProvider(Resource("Torznab", "NopeSettings", new List<Field>()), false));

            ex.Errors.Select(e => e.PropertyName).Should().Contain("ConfigContract");
        }

        [Test]
        public void should_reject_null_fields()
        {
            var ex = Assert.Throws<ValidationException>(() => Subject.CreateProvider(Resource("Torznab", "TorznabSettings", null), false));

            ex.Errors.Select(e => e.PropertyName).Should().Contain("Fields");
        }

        [Test]
        public void mapper_should_reject_unknown_config_contract_with_validation_error()
        {
            var ex = Assert.Throws<ValidationException>(() => IndexerController.ResourceMapper.ToModel(Resource("Torznab", "NopeSettings", new List<Field>()), null));

            ex.Errors.Select(e => e.PropertyName).Should().Contain("ConfigContract");
        }

        [Test]
        public void custom_format_should_reject_unknown_specification_with_validation_error()
        {
            var resource = new CustomFormatResource
            {
                Name = "Test",
                Specifications = new List<CustomFormatSpecificationSchema>
                {
                    new CustomFormatSpecificationSchema { Implementation = "Nope", Fields = new List<Field>() }
                }
            };

            var ex = Assert.Throws<ValidationException>(() => resource.ToModel(new List<ICustomFormatSpecification>()));

            ex.Errors.Select(e => e.PropertyName).Should().Contain("Implementation");
        }
    }
}
