using AgOpenGPS.Helpers;
using NUnit.Framework;

namespace AgOpenGPS.Tests.Helpers
{
    public class PgnFrameValidatorTests
    {
        private static byte[] BuildValidFrame(byte source, byte pgn, byte[] payload)
        {
            byte[] frame = new byte[5 + payload.Length + 1];
            frame[0] = 0x80;
            frame[1] = 0x81;
            frame[2] = source;
            frame[3] = pgn;
            frame[4] = (byte)payload.Length;

            for (int i = 0; i < payload.Length; i++)
            {
                frame[5 + i] = payload[i];
            }

            byte crc = 0;
            for (int i = 2; i < frame.Length - 1; i++)
            {
                crc += frame[i];
            }

            frame[frame.Length - 1] = crc;
            return frame;
        }

        [Test]
        public void TryValidateFrame_NullOrShortPacket_ReturnsFalse()
        {
            Assert.That(PgnFrameValidator.TryValidateFrame(null, out _, out _), Is.False);
            Assert.That(PgnFrameValidator.TryValidateFrame(new byte[] { 0x80, 0x81, 0x7F, 0xD6, 0x00 }, out _, out _), Is.False);
        }

        [Test]
        public void TryValidateFrame_BadChecksum_ReturnsFalse()
        {
            byte[] frame = BuildValidFrame(0x7F, 222, new byte[] { 0x01, 0x01 });
            frame[frame.Length - 1] ^= 0xFF;

            Assert.That(PgnFrameValidator.TryValidateFrame(frame, out _, out _), Is.False);
        }

        [Test]
        public void HasValidPayloadForPgn_Truncated0xD6_ReturnsFalse()
        {
            // Previously passed header/CRC check and crashed with ArgumentException reading bytes 5..55.
            byte[] shortFix = BuildValidFrame(0x7C, 0xD6, new byte[4]);

            Assert.That(PgnFrameValidator.TryValidateFrame(shortFix, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(shortFix, pgn, payloadLength), Is.False);
        }

        [Test]
        public void HasValidPayloadForPgn_Valid0xD6_ReturnsTrue()
        {
            byte[] validFix = BuildValidFrame(0x7C, 0xD6, new byte[51]);

            Assert.That(PgnFrameValidator.TryValidateFrame(validFix, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(validFix, pgn, payloadLength), Is.True);
        }

        [Test]
        public void HasValidPayloadForPgn_Pgn221WithPayloadLengthLessThanTwo_ReturnsFalse()
        {
            // Previously caused ArgumentOutOfRangeException via Encoding.UTF8.GetString(data, 7, data[4] - 2).
            byte[] frame = new byte[10];
            frame[0] = 0x80;
            frame[1] = 0x81;
            frame[2] = 0x7F;
            frame[3] = 221;
            frame[4] = 1; // payloadLength < 2
            frame[5] = 5;
            frame[6] = (byte)(frame[2] + frame[3] + frame[4] + frame[5]);

            Assert.That(PgnFrameValidator.TryValidateFrame(frame, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(frame, pgn, payloadLength), Is.False);
        }

        [Test]
        public void HasValidPayloadForPgn_ValidPgn221_ReturnsTrue()
        {
            byte[] frame = BuildValidFrame(0x7F, 221, new byte[] { 5, 0, (byte)'O', (byte)'K' });

            Assert.That(PgnFrameValidator.TryValidateFrame(frame, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(frame, pgn, payloadLength), Is.True);
        }

        [Test]
        public void HasValidPayloadForPgn_ShortPgn222_ReturnsFalse()
        {
            // Previously passed data.Length < 6 check on 6-byte frames and crashed indexing data[6].
            byte[] shortNudge = BuildValidFrame(0x7F, 222, new byte[0]);
            byte[] oneByteNudge = BuildValidFrame(0x7F, 222, new byte[] { 0x01 });

            Assert.That(PgnFrameValidator.TryValidateFrame(shortNudge, out byte pgn0, out int len0), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(shortNudge, pgn0, len0), Is.False);

            Assert.That(PgnFrameValidator.TryValidateFrame(oneByteNudge, out byte pgn1, out int len1), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(oneByteNudge, pgn1, len1), Is.False);
        }

        [Test]
        public void HasValidPayloadForPgn_ValidPgn222_ReturnsTrue()
        {
            byte[] validNudge = BuildValidFrame(0x7F, 222, new byte[] { 0x01, 0x01 });

            Assert.That(PgnFrameValidator.TryValidateFrame(validNudge, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(validNudge, pgn, payloadLength), Is.True);
        }

        [Test]
        public void HasValidPayloadForPgn_ShortPgn0xD4_ReturnsFalse()
        {
            byte[] emptyDisconnect = BuildValidFrame(0x79, 0xD4, new byte[0]);

            Assert.That(PgnFrameValidator.TryValidateFrame(emptyDisconnect, out byte pgn, out int payloadLength), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(emptyDisconnect, pgn, payloadLength), Is.False);
        }

        [Test]
        public void HasValidPayloadForPgn_ValidPgn253And234_ReturnsTrue()
        {
            byte[] steerReturn = BuildValidFrame(0x7E, 253, new byte[8]);
            byte[] remoteSwitches = BuildValidFrame(0x7B, 234, new byte[8]);

            Assert.That(PgnFrameValidator.TryValidateFrame(steerReturn, out byte pgn253, out int len253), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(steerReturn, pgn253, len253), Is.True);

            Assert.That(PgnFrameValidator.TryValidateFrame(remoteSwitches, out byte pgn234, out int len234), Is.True);
            Assert.That(PgnFrameValidator.HasValidPayloadForPgn(remoteSwitches, pgn234, len234), Is.True);
        }
    }
}
