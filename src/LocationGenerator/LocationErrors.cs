using System;
using System.IO;

namespace ValeriusLocationGenerator
{
    internal enum Failure
    {
        GeneratorNotInitialized,
        UnsupportedTerrainFormat,
        InvalidTerrainCount,
        InvalidTerrainFootprint,
        InvalidBlendProfileLength,
        InvalidBlendWidth,
        UnexpectedTerrainData,
        LocationNameRequired,
    }

    internal static class Errors
    {
        internal static InvalidOperationException Operation(Failure failure, params object[] context) =>
            Identify(new InvalidOperationException(Message(failure, context)), failure, context);

        internal static InvalidDataException Data(Failure failure, params object[] context) =>
            Identify(new InvalidDataException(Message(failure, context)), failure, context);

        internal static ArgumentException Argument(Failure failure, string parameter) =>
            Identify(new ArgumentException(Message(failure), parameter), failure, Array.Empty<object>());

        private static T Identify<T>(T exception, Failure failure, object[] context) where T : Exception
        {
            exception.Data[nameof(Failure)] = failure;
            if (context.Length > 0)
                exception.Data[nameof(context)] = context;
            return exception;
        }

        internal static string Message(Failure failure, params object[] context) =>
            string.Format(Template(failure), context);

        private static string Template(Failure failure)
        {
            switch (failure)
            {
                case Failure.GeneratorNotInitialized:
                    return "Initialize the location generator before registration.";
                case Failure.UnsupportedTerrainFormat:
                    return "Unsupported location terrain format";
                case Failure.InvalidTerrainCount:
                    return "Invalid location terrain count";
                case Failure.InvalidTerrainFootprint:
                    return "Invalid location terrain footprint";
                case Failure.InvalidBlendProfileLength:
                    return "Invalid blend profile length";
                case Failure.InvalidBlendWidth:
                    return "Invalid blend width";
                case Failure.UnexpectedTerrainData:
                    return "Unexpected terrain data";
                case Failure.LocationNameRequired:
                    return "Location name required";
                default:
                    throw new ArgumentOutOfRangeException(nameof(failure));
            }
        }
    }
}
