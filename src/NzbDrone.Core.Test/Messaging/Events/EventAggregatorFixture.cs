using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Common;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Messaging;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Messaging.Events
{
    [TestFixture]
    public class EventAggregatorFixture : TestBase<EventAggregator>
    {
        private Mock<IHandle<EventA>> _handlerA1;
        private Mock<IHandle<EventA>> _handlerA2;

        private Mock<IHandle<EventB>> _handlerB1;
        private Mock<IHandle<EventB>> _handlerB2;

        private Mock<IHandle<LifecycleEventA>> _lifecycleHandler;

        [SetUp]
        public void Setup()
        {
            _handlerA1 = new Mock<IHandle<EventA>>();
            _handlerA2 = new Mock<IHandle<EventA>>();
            _handlerB1 = new Mock<IHandle<EventB>>();
            _handlerB2 = new Mock<IHandle<EventB>>();
            _lifecycleHandler = new Mock<IHandle<LifecycleEventA>>();

            Mocker.GetMock<IServiceFactory>()
                  .Setup(c => c.BuildAll<IHandle<EventA>>())
                  .Returns(new List<IHandle<EventA>> { _handlerA1.Object, _handlerA2.Object });

            Mocker.GetMock<IServiceFactory>()
                  .Setup(c => c.BuildAll<IHandle<EventB>>())
                  .Returns(new List<IHandle<EventB>> { _handlerB1.Object, _handlerB2.Object });

            Mocker.GetMock<IServiceFactory>()
                  .Setup(c => c.BuildAll<IHandle<LifecycleEventA>>())
                  .Returns(new List<IHandle<LifecycleEventA>> { _lifecycleHandler.Object });
        }

        private void GivenExiting(bool exiting)
        {
            Mocker.GetMock<IRuntimeInfo>()
                  .SetupGet(c => c.IsExiting)
                  .Returns(exiting);
        }

        [Test]
        public void should_publish_event_to_handlers()
        {
            var eventA = new EventA();

            Subject.PublishEvent(eventA);

            _handlerA1.Verify(c => c.Handle(eventA), Times.Once());
            _handlerA2.Verify(c => c.Handle(eventA), Times.Once());
        }

        [Test]
        public void should_not_publish_to_incompatible_handlers()
        {
            var eventA = new EventA();

            Subject.PublishEvent(eventA);

            _handlerA1.Verify(c => c.Handle(eventA), Times.Once());
            _handlerA2.Verify(c => c.Handle(eventA), Times.Once());

            _handlerB1.Verify(c => c.Handle(It.IsAny<EventB>()), Times.Never());
            _handlerB2.Verify(c => c.Handle(It.IsAny<EventB>()), Times.Never());
        }

        [Test]
        public void broken_handler_should_not_effect_others_handler()
        {
            var eventA = new EventA();

            _handlerA1.Setup(c => c.Handle(It.IsAny<EventA>()))
                       .Throws(new NotImplementedException());

            Subject.PublishEvent(eventA);

            _handlerA1.Verify(c => c.Handle(eventA), Times.Once());
            _handlerA2.Verify(c => c.Handle(eventA), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_surface_the_error_when_subscribers_cannot_be_created()
        {
            Mocker.GetMock<IServiceFactory>()
                  .Setup(c => c.BuildAll<IHandle<EventA>>())
                  .Throws(new InvalidOperationException("database is broken"));

            Assert.Throws<InvalidOperationException>(() => Subject.PublishEvent(new EventA()));
        }

        [Test]
        public void should_drop_event_when_container_is_disposed_while_resolving_subscribers()
        {
            var disposed = false;

            Mocker.GetMock<IServiceFactory>()
                  .SetupGet(c => c.IsDisposed)
                  .Returns(() => disposed);

            Mocker.GetMock<IServiceFactory>()
                  .Setup(c => c.BuildAll<IHandle<EventA>>())
                  .Returns(() =>
                  {
                      disposed = true;
                      throw new InvalidOperationException("container is disposed");
                  });

            Assert.DoesNotThrow(() => Subject.PublishEvent(new EventA()));
        }

        [Test]
        public void should_publish_lifecycle_event_when_not_exiting()
        {
            GivenExiting(false);

            var lifecycleEvent = new LifecycleEventA();

            Subject.PublishEvent(lifecycleEvent);

            _lifecycleHandler.Verify(c => c.Handle(lifecycleEvent), Times.Once());
        }

        [Test]
        public void should_block_lifecycle_event_when_exiting()
        {
            GivenExiting(true);

            var lifecycleEvent = new LifecycleEventA();

            Subject.PublishEvent(lifecycleEvent);

            _lifecycleHandler.Verify(c => c.Handle(It.IsAny<LifecycleEventA>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_still_publish_non_lifecycle_event_when_exiting()
        {
            GivenExiting(true);

            var eventA = new EventA();

            Subject.PublishEvent(eventA);

            _handlerA1.Verify(c => c.Handle(eventA), Times.Once());
            _handlerA2.Verify(c => c.Handle(eventA), Times.Once());
        }
    }

    public class EventA : IEvent
    {
    }

    public class EventB : IEvent
    {
    }

    [LifecycleEvent]
    public class LifecycleEventA : IEvent
    {
    }
}
