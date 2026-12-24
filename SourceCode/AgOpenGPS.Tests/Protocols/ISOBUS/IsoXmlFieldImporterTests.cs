using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using AgOpenGPS.Core;
using AgOpenGPS.Core.Models;
using AgOpenGPS.Protocols.ISOBUS;
using NUnit.Framework;

namespace AgOpenGPS.Tests.Protocols.ISOBUS
{
    public class IsoXmlFieldImporterTests
    {
        private const string Outer = "<LSG A=\"1\">"
            + "<PNT A=\"2\" C=\"52.000\" D=\"5.000\"/><PNT A=\"2\" C=\"52.000\" D=\"5.004\"/>"
            + "<PNT A=\"2\" C=\"52.004\" D=\"5.004\"/><PNT A=\"2\" C=\"52.004\" D=\"5.000\"/></LSG>";

        private string _baseDirectory;

        [SetUp]
        public void SetUp()
        {
            _baseDirectory = Path.Combine(Path.GetTempPath(), "IsoXmlFieldImporterTests_" + Guid.NewGuid());
            Directory.CreateDirectory(_baseDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_baseDirectory))
                Directory.Delete(_baseDirectory, recursive: true);
        }

        // A square ring with its lower left corner at the given position
        private static string Ring(string type, double lat, double lon)
        {
            string Point(double y, double x) =>
                FormattableString.Invariant($"<PNT A=\"2\" C=\"{y}\" D=\"{x}\"/>");

            const double size = 0.0005;
            return "<LSG A=\"" + type + "\">" + Point(lat, lon) + Point(lat, lon + size)
                + Point(lat + size, lon + size) + Point(lat + size, lon) + "</LSG>";
        }

        private List<CBoundaryList> Import(string polygons)
        {
            var xml = new XmlDocument();
            xml.LoadXml("<PFD A=\"PFD1\" C=\"Field\" D=\"0\">" + polygons + "</PFD>");

            var appModel = new ApplicationModel(new DirectoryInfo(_baseDirectory));
            var importer = new IsoXmlFieldImporter(xml.DocumentElement.ChildNodes, appModel);
            importer.TryGetOrigin(out Wgs84 origin);
            appModel.LocalPlane = new LocalPlane(origin, appModel.SharedFieldProperties);

            return importer.GetBoundaries();
        }

        [Test]
        public void InteriorRingsOfTheFieldBecomeInnerBoundaries()
        {
            List<CBoundaryList> boundaries = Import(
                "<PLN A=\"1\">" + Outer + Ring("2", 52.001, 5.001) + Ring("2", 52.003, 5.002) + "</PLN>");

            Assert.That(boundaries.Select(b => b.fenceLine.Count), Is.EqualTo(new[] { 4, 4, 4 }));

            foreach (CBoundaryList boundary in boundaries) boundary.CalculateFenceArea(0);
            Assert.That(boundaries[0].area, Is.EqualTo(122000).Within(1000));
            Assert.That(boundaries[1].area, Is.EqualTo(1900).Within(50));
            Assert.That(boundaries[2].area, Is.EqualTo(1900).Within(50));
        }

        [Test]
        public void ObstaclePolygonsAreStillInnerBoundaries()
        {
            List<CBoundaryList> boundaries = Import(
                "<PLN A=\"1\">" + Outer + Ring("2", 52.001, 5.001) + "</PLN>"
                + "<PLN A=\"6\">" + Ring("1", 52.003, 5.002) + "</PLN>");

            Assert.That(boundaries, Has.Count.EqualTo(3));
        }

        [Test]
        public void InteriorRingWithoutAnOuterRingIsNotTheField()
        {
            List<CBoundaryList> boundaries = Import("<PLN A=\"1\">" + Ring("2", 52.001, 5.001) + "</PLN>");

            Assert.That(boundaries, Is.Empty);
        }
    }
}
