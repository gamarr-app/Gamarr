using System;
using System.Linq;
using System.Text.Json;
using NzbDrone.Core.Messaging.Commands;
using Gamarr.Http.REST;

namespace Gamarr.Api.V3.Commands
{
    internal static class CommandRequestBody
    {
        // The command a request body describes, or a 400 saying what is wrong with it
        public static Command Read(Func<Command> deserialize, string commandName)
        {
            Command command;

            try
            {
                command = deserialize();
            }
            catch (JsonException e)
            {
                // A field the command can't hold (an enum value from a newer or
                // hand-written client, a wrong type): the caller's mistake, so a
                // 400 that names the field instead of a 500 that reaches Sentry.
                // JsonException.Message embeds serializer internals (CLR type names, line and byte
                // offsets); the Path is the caller-facing part.
                var field = string.IsNullOrWhiteSpace(e.Path) || e.Path == "$" ? "the request body" : $"'{e.Path.TrimStart('$', '.')}'";
                throw new BadRequestException($"Invalid value for {field} in command '{commandName}'");
            }

            if (command == null)
            {
                throw new BadRequestException($"Invalid body for command '{commandName}'");
            }

            // Required-input checks before the command is queued: without these a
            // missing field surfaces as an exception on the executor thread, which
            // the client never sees and which reaches Sentry as a crash.
            var validationFailures = command.GetValidationFailures().ToList();

            if (validationFailures.Any())
            {
                throw new BadRequestException($"Invalid {commandName} command: {string.Join(", ", validationFailures)}");
            }

            return command;
        }
    }
}
