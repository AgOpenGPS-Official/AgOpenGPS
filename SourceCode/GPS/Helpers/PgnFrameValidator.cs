using System;

namespace AgOpenGPS.Helpers
{
    /// <summary>
    /// Validates incoming AgOpenGPS binary PGN frames (header, length, CRC, and per-PGN minimum payload bounds).
    /// </summary>
    public static class PgnFrameValidator
    {
        public const byte HeaderByte0 = 0x80;
        public const byte HeaderByte1 = 0x81;

        /// <summary>
        /// Validates the standard PGN header, declared payload length, and modulo-256 CRC byte.
        /// </summary>
        public static bool TryValidateFrame(byte[] data, out byte pgn, out int payloadLength)
        {
            pgn = 0;
            payloadLength = 0;

            if (data == null || data.Length < 6)
            {
                return false;
            }

            if (data[0] != HeaderByte0 || data[1] != HeaderByte1)
            {
                return false;
            }

            payloadLength = data[4];
            int crcIndex = payloadLength + 5;
            if (crcIndex >= data.Length)
            {
                return false;
            }

            byte checksum = 0;
            for (int j = 2; j < crcIndex; j++)
            {
                checksum += data[j];
            }

            if (data[crcIndex] != checksum)
            {
                return false;
            }

            pgn = data[3];
            return true;
        }

        /// <summary>
        /// Verifies that a validated PGN frame carries enough payload bytes for the specific PGN handler.
        /// </summary>
        public static bool HasValidPayloadForPgn(byte[] data, byte pgn, int payloadLength)
        {
            if (data == null || payloadLength < 0 || data.Length <= payloadLength + 5)
            {
                return false;
            }

            switch (pgn)
            {
                case 0xD6: // GPS + IMU fused fix (reads bytes 5..55, CRC at 56)
                    return payloadLength >= 51 && data.Length >= 57;

                case 0xD3: // External IMU
                case 253:  // AutoSteer return
                case 234:  // Remote switches
                    return data.Length == 14 && payloadLength >= 8;

                case 0xD4: // IMU disconnect (reads data[5])
                    return payloadLength >= 1 && data.Length >= 7;

                case 0xF0: // ISOBUS heartbeat (variable payload)
                    return true;

                case 250: // Sensor data
                    return data.Length == 14 && payloadLength >= 1;

                case 221: // Hardware message (bytes 5, 6 + UTF-8 message starting at byte 7, length = payloadLength - 2)
                    return data.Length >= 9 && payloadLength >= 2;

                case 222: // Remote track nudge/cycle (reads data[5] mask and data[6] command)
                    return payloadLength >= 2 && data.Length >= 8;

                default:
                    return true;
            }
        }
    }
}
