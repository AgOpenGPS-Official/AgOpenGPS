using System;
using System.IO;
using AgOpenGPS.Core.AgShare;
using NUnit.Framework;

namespace AgOpenGPS.Core.Tests.AgShare
{
    public class AgSharePathSafetyTests
    {
        private string _fieldsRoot;

        [SetUp]
        public void SetUp()
        {
            _fieldsRoot = Path.Combine(Path.GetTempPath(), "AgSharePathSafetyTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_fieldsRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_fieldsRoot))
            {
                Directory.Delete(_fieldsRoot, recursive: true);
            }
        }

        [TestCase("North 40")]
        [TestCase("Field_1 - Corn (2026)")]
        [TestCase("Talhao 3.5ha")]
        [TestCase("A")]
        public void IsSafeFieldName_ValidNames_ReturnsTrue(string name)
        {
            Assert.That(AgSharePathSafety.IsSafeFieldName(name), Is.True);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase(".")]
        [TestCase("..")]
        [TestCase("..\\evil")]
        [TestCase("../evil")]
        [TestCase("a\\b")]
        [TestCase("a/b")]
        [TestCase("C:\\Windows\\Temp")]
        [TestCase("\\\\server\\share\\field")]
        [TestCase("field:stream")]
        [TestCase("trailingdot.")]
        [TestCase("CON")]
        [TestCase("nul.txt")]
        [TestCase("COM1")]
        [TestCase("bad*name")]
        [TestCase("bad?name")]
        public void IsSafeFieldName_UnsafeOrTraversalNames_ReturnsFalse(string name)
        {
            Assert.That(AgSharePathSafety.IsSafeFieldName(name), Is.False);
        }

        [Test]
        public void ResolveSafeFieldDirectory_ValidName_ResolvesDirectChild()
        {
            string resolved = AgSharePathSafety.ResolveSafeFieldDirectory(_fieldsRoot, "North 40");

            string expected = Path.GetFullPath(Path.Combine(_fieldsRoot, "North 40"));
            Assert.That(resolved, Is.EqualTo(expected));
        }

        [TestCase("..\\outside")]
        [TestCase("../../outside")]
        [TestCase("C:\\Temp\\Escape")]
        [TestCase("sub\\nested")]
        [TestCase("..")]
        [TestCase(".")]
        public void ResolveSafeFieldDirectory_TraversalOrRootedName_ThrowsArgumentException(string unsafeName)
        {
            Assert.Throws<ArgumentException>(() =>
                AgSharePathSafety.ResolveSafeFieldDirectory(_fieldsRoot, unsafeName));
        }

        [Test]
        public void ResolveSafeFieldDirectory_EmptyBaseDirectory_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() =>
                AgSharePathSafety.ResolveSafeFieldDirectory("", "ValidField"));
        }
    }
}
