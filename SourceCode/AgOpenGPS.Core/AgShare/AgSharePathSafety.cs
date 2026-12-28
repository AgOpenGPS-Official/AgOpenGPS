using System;
using System.IO;

namespace AgOpenGPS.Core.AgShare
{
    /// <summary>
    /// Validates AgShare field names and resolves local field directories safely within the fields root.
    /// </summary>
    public static class AgSharePathSafety
    {
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        private static readonly string[] WindowsReservedNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// <summary>
        /// Returns true if <paramref name="fieldName"/> is a safe single directory name with no path traversal.
        /// </summary>
        public static bool IsSafeFieldName(string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
            {
                return false;
            }

            string trimmed = fieldName.Trim();
            if (trimmed.Length == 0 || trimmed == "." || trimmed == "..")
            {
                return false;
            }

            if (trimmed.EndsWith(".", StringComparison.Ordinal))
            {
                return false;
            }

            if (Path.IsPathRooted(trimmed))
            {
                return false;
            }

            if (trimmed.IndexOf('/') >= 0 || trimmed.IndexOf('\\') >= 0 || trimmed.IndexOf(':') >= 0)
            {
                return false;
            }

            if (trimmed.IndexOfAny(InvalidFileNameChars) >= 0)
            {
                return false;
            }

            string baseName = trimmed;
            int dotIndex = baseName.IndexOf('.');
            if (dotIndex >= 0)
            {
                baseName = baseName.Substring(0, dotIndex);
            }

            foreach (string reserved in WindowsReservedNames)
            {
                if (string.Equals(baseName, reserved, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Resolves a field directory strictly as a direct child of <paramref name="fieldsDirectory"/>.
        /// Throws <see cref="ArgumentException"/> if <paramref name="fieldName"/> is unsafe or escapes the root.
        /// </summary>
        public static string ResolveSafeFieldDirectory(string fieldsDirectory, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldsDirectory))
            {
                throw new ArgumentException("Fields directory cannot be null or empty.", nameof(fieldsDirectory));
            }

            if (!IsSafeFieldName(fieldName))
            {
                throw new ArgumentException($"Unsafe field name rejected: '{fieldName}'", nameof(fieldName));
            }

            string trimmedName = fieldName.Trim();
            string baseFull = Path.GetFullPath(fieldsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string combinedFull = Path.GetFullPath(Path.Combine(baseFull, trimmedName));
            string basePrefix = baseFull + Path.DirectorySeparatorChar;

            if (!combinedFull.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetDirectoryName(combinedFull), baseFull, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Resolved path escapes fields directory for field name: '{fieldName}'", nameof(fieldName));
            }

            return combinedFull;
        }
    }
}
