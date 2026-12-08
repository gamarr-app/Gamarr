using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.EnsureThat;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    public class ImportResult
    {
        public ImportDecision ImportDecision { get; private set; }
        public List<string> Errors { get; private set; }

        // The exception behind a failed import, when there was one. Errors holds
        // only its flattened text, which callers cannot classify.
        public Exception Exception { get; private set; }

        public ImportResultType Result
        {
            get
            {
                if (Errors.Any())
                {
                    if (ImportDecision.Approved)
                    {
                        return ImportResultType.Skipped;
                    }

                    return ImportResultType.Rejected;
                }

                return ImportResultType.Imported;
            }
        }

        public ImportResult(ImportDecision importDecision, params string[] errors)
        {
            Ensure.That(importDecision, () => importDecision).IsNotNull();

            ImportDecision = importDecision;
            Errors = errors.ToList();
        }

        public ImportResult(ImportDecision importDecision, Exception exception, params string[] errors)
            : this(importDecision, errors)
        {
            Exception = exception;
        }
    }
}
