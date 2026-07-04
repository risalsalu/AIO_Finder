using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.UnitTests;

public class UnitTest1
{
    [Fact]
    public void TestHaversineDistanceCalculation()
    {
        // Coordinates for Kochi and Bengaluru
        double lat1 = 9.9816;
        double lon1 = 76.2999;
        double lat2 = 12.9716;
        double lon2 = 77.5946;

        double distance = CalculateHaversineDistance(lat1, lon1, lat2, lon2);

        // The real distance between Kochi and Bengaluru is approx 360-370 km
        Assert.True(distance > 340 && distance < 380, $"Expected distance between 340 and 380 km, but got {distance}");
    }

    [Fact]
    public void TestDeduplicationLogic()
    {
        var list = new List<Business>
        {
            new Business { GooglePlaceId = "g-1", Name = "Coffee Cafe", Latitude = 10.0, Longitude = 76.0, Address = "Kochi" },
            new Business { GooglePlaceId = "g-1", Name = "Coffee Cafe Cafe", Latitude = 10.0, Longitude = 76.0, Address = "Kochi" }, // Duplicate by PlaceId
            new Business { GooglePlaceId = "osm-1", Name = "Coffee Cafe", Latitude = 10.0001, Longitude = 76.0001, Address = "Kochi" } // Duplicate by name + coordinates
        };

        var result = Deduplicate(list);

        Assert.Single(result);
        Assert.Equal("Coffee Cafe", result[0].Name);
    }

    private double CalculateHaversineDistance(double lat1, double lon1, double lat2, double lon2)
    {
        var R = 6371; // Earth's radius in KM
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = 
            Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
            Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * 
            Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private double ToRadians(double angle)
    {
        return Math.PI * angle / 180.0;
    }

    private List<Business> Deduplicate(IEnumerable<Business> businesses)
    {
        var unique = new List<Business>();
        foreach (var b in businesses)
        {
            bool isDuplicate = false;
            foreach (var u in unique)
            {
                if (!string.IsNullOrEmpty(b.GooglePlaceId) && !string.IsNullOrEmpty(u.GooglePlaceId) && b.GooglePlaceId == u.GooglePlaceId)
                {
                    isDuplicate = true;
                    break;
                }

                var nameB = NormalizeString(b.Name);
                var nameU = NormalizeString(u.Name);
                var addrB = NormalizeString(b.Address);
                var addrU = NormalizeString(u.Address);

                if (!string.IsNullOrEmpty(nameB) && nameB == nameU && !string.IsNullOrEmpty(addrB) && addrB == addrU)
                {
                    isDuplicate = true;
                    break;
                }

                if (!string.IsNullOrEmpty(nameB) && nameB == nameU)
                {
                    var dist = CalculateHaversineDistance(b.Latitude, b.Longitude, u.Latitude, u.Longitude);
                    if (dist < 0.05)
                    {
                        isDuplicate = true;
                        break;
                    }
                }
            }

            if (!isDuplicate)
            {
                unique.Add(b);
            }
        }
        return unique;
    }

    [Fact]
    public void TestHexagonalCellGeneration()
    {
        double lat = 9.9816;
        double lng = 76.2999;
        double radius = 20.0;

        var cells = GenerateSearchCells(lat, lng, radius);

        // Should return 7 cells (1 center + 6 outer hex ring points)
        Assert.Equal(7, cells.Count);
        
        // The first cell should be the center
        Assert.Equal(lat, cells[0].Latitude);
        Assert.Equal(lng, cells[0].Longitude);
        Assert.Equal(radius, cells[0].Radius);

        // Other cells should have radius = 0.60 * radius (12.0)
        for (int i = 1; i < 7; i++)
        {
            Assert.Equal(12.0, cells[i].Radius);
            // Verify offset distance
            double dist = CalculateHaversineDistance(lat, lng, cells[i].Latitude, cells[i].Longitude);
            Assert.True(Math.Abs(dist - 11.0) < 0.5, $"Cell {i} distance should be approx 11 KM, but was {dist}");
        }
    }

    private struct SearchCell
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double Radius { get; set; }
    }

    private List<SearchCell> GenerateSearchCells(double lat, double lng, double radiusKm)
    {
        var cells = new List<SearchCell>();
        cells.Add(new SearchCell { Latitude = lat, Longitude = lng, Radius = radiusKm });

        if (radiusKm <= 5.0)
        {
            return cells;
        }

        double dist = radiusKm * 0.55;
        double cellRadius = radiusKm * 0.60;

        for (int i = 0; i < 6; i++)
        {
            double angle = i * 60.0 * Math.PI / 180.0;
            double dx = dist * Math.Cos(angle);
            double dy = dist * Math.Sin(angle);

            double deltaLat = dy / 111.0;
            double deltaLng = dx / (111.0 * Math.Cos(lat * Math.PI / 180.0));

            cells.Add(new SearchCell
            {
                Latitude = lat + deltaLat,
                Longitude = lng + deltaLng,
                Radius = cellRadius
            });
        }

        return cells;
    }

    private string NormalizeString(string? val)
    {
        if (string.IsNullOrEmpty(val)) return string.Empty;
        return new string(val.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c)).ToArray());
    }
}