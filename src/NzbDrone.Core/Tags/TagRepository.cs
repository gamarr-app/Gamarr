using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Tags
{
    public interface ITagRepository : IBasicRepository<Tag>
    {
        Tag GetByLabel(string label);
        Tag FindByLabel(string label);
        List<Tag> GetTags(HashSet<int> tagIds);
    }

    public class TagRepository : BasicRepository<Tag>, ITagRepository
    {
        public TagRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public Tag GetByLabel(string label)
        {
            var model = FindByLabel(label);

            if (model == null)
            {
                throw new InvalidOperationException("Didn't find tag with label " + label);
            }

            return model;
        }

        // Labels are stored lower-cased (TagService.Add/Update), so the lookup is
        // too: comparing the caller's casing missed "Retro" when "retro" existed.
        public Tag FindByLabel(string label)
        {
            var normalized = label.ToLowerInvariant();

            return Query(x => x.Label == normalized).SingleOrDefault();
        }

        public List<Tag> GetTags(HashSet<int> tagIds)
        {
            return Query(t => tagIds.Contains(t.Id));
        }
    }
}
