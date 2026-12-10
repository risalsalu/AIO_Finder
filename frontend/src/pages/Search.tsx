import React, { useState, useEffect, useMemo } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import api from '../lib/axios';
import { escapeHtml, safeHttpUrl } from '../lib/html';
import { MapContainer, TileLayer, Marker, Popup, Circle, useMap } from 'react-leaflet';
import L from 'leaflet';
import 'leaflet.markercluster/dist/MarkerCluster.css';
import 'leaflet.markercluster/dist/MarkerCluster.Default.css';
import 'leaflet.markercluster';
import { 
  Search as SearchIcon, 
  Globe, 
  CheckCircle2, 
  Compass,
  Download,
  SlidersHorizontal,
  Locate,
  FileJson,
  FileSpreadsheet,
  FileText,
  MapPin
} from 'lucide-react';

// Leaflet Marker Icon override using CDN links
const DefaultIcon = L.icon({
  iconUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon.png',
  shadowUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-shadow.png',
  iconSize: [25, 41],
  iconAnchor: [12, 41],
  popupAnchor: [1, -34],
});
L.Marker.prototype.options.icon = DefaultIcon;

const AnimatedPulseIcon = L.divIcon({
  className: 'gps-pulse-marker',
  html: '<div class="relative"><div class="absolute -top-3.5 -left-3.5 h-8 w-8 bg-rose-500 rounded-full animate-ping opacity-75"></div><div class="h-4 w-4 bg-rose-600 rounded-full border-2 border-white shadow-md relative z-10"></div></div>',
  iconSize: [16, 16],
  iconAnchor: [8, 8]
});

interface DiscoveredBusiness {
  id: string;
  googlePlaceId: string;
  name: string;
  address: string;
  phone?: string;
  website?: string;
  email?: string;
  rating: number;
  reviewCount: number;
  latitude: number;
  longitude: number;
  category: string;
  subcategory?: string;
  googleMapsUrl?: string;
  businessStatus?: string;
  openingHours?: string;
  primaryPhotoUrl?: string;
  distance: number;
  street?: string;
  area?: string;
  city?: string;
  district?: string;
  state?: string;
  country?: string;
  postalCode?: string;
  priceLevel?: string;
  description?: string;
  accessibilityInfo?: string;
}

// Sub-component to center map dynamically when coordinates change and fit radius bounds
const ChangeMapView: React.FC<{ center: [number, number]; radius: number }> = ({ center, radius }) => {
  const map = useMap();
  useEffect(() => {
    if (!map) return;
    map.setView(center, map.getZoom());
    // Auto-fit to circle bounds so spatial coverage is fully visible
    const circle = L.circle(center, { radius: radius * 1000 }).addTo(map);
    map.fitBounds(circle.getBounds(), { padding: [10, 10] });
    circle.remove();
  }, [center, radius, map]);
  return null;
};

const MarkerCluster: React.FC<{ 
  businesses: DiscoveredBusiness[];
  importedPlaceIds: Set<string>;
  onImport: (id: string) => void;
}> = ({ businesses, importedPlaceIds, onImport }) => {
  const map = useMap();

  useEffect(() => {
    if (!map || !businesses || businesses.length === 0) return;

    // Create the cluster group
    const markerClusterGroup = L.markerClusterGroup({
      showCoverageOnHover: false,
      zoomToBoundsOnClick: true,
      maxClusterRadius: 40
    });

    businesses.forEach((business) => {
      const biz = {
        ...business,
        name: escapeHtml(business.name), address: escapeHtml(business.address),
        phone: escapeHtml(business.phone),
        website: escapeHtml(safeHttpUrl(business.website)),
        primaryPhotoUrl: escapeHtml(safeHttpUrl(business.primaryPhotoUrl)),
        googleMapsUrl: escapeHtml(safeHttpUrl(business.googleMapsUrl)),
      };
      const isImported = importedPlaceIds.has(biz.googlePlaceId);

      // Create a popup DOM container
      const popupDiv = document.createElement('div');
      popupDiv.className = 'space-y-2 p-1 font-sans text-xs';
      
      let photoHtml = '';
      if (biz.primaryPhotoUrl) {
        photoHtml = `<img src="${biz.primaryPhotoUrl}" alt="${biz.name}" class="w-full h-20 object-cover rounded-lg mb-1" style="width:100%; height:80px; object-fit:cover; border-radius:6px; margin-bottom:4px;" />`;
      }

      let phoneHtml = '';
      if (biz.phone) {
        phoneHtml = `<div class="flex items-center gap-1.5" style="display:flex; align-items:center; gap:6px;"><span style="color:#3b82f6;">📞</span> <span>${biz.phone}</span></div>`;
      }

      let websiteHtml = '';
      if (biz.website) {
        websiteHtml = `<div class="flex items-center gap-1.5" style="display:flex; align-items:center; gap:6px;"><span style="color:#3b82f6;">🌐</span> <a href="${biz.website}" target="_blank" rel="noreferrer" class="underline text-primary hover:text-primary" style="color:#3b82f6; text-decoration:underline;">Visit Website</a></div>`;
      }

      let ratingHtml = '<div style="color:#f59e0b; font-weight:bold;">No rating</div>';
      if (biz.rating > 0) {
        ratingHtml = `<div class="flex items-center gap-1" style="display:flex; align-items:center; gap:4px; color:#f59e0b; font-weight:bold;">★ <span>${biz.rating} (${biz.reviewCount})</span></div>`;
      }

      let actionButtonHtml: string;
      if (isImported) {
        actionButtonHtml = `<div class="w-full text-center py-1.5 bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 rounded-lg font-bold text-[10px]" style="width:100%; text-align:center; padding:6px 0; background:rgba(16,185,129,0.1); border:1px solid rgba(16,185,129,0.2); color:#10b981; border-radius:6px; font-weight:bold; font-size:10px;">✓ In CRM</div>`;
      } else {
        const btnId = `btn-import-${biz.id}`;
        actionButtonHtml = `<button id="${btnId}" class="w-full py-1.5 bg-primary text-primary-foreground hover:bg-primary/95 rounded-lg font-bold text-[10px] shadow cursor-pointer transition" style="width:100%; padding:6px 0; background:#3b82f6; color:#ffffff; border:none; border-radius:6px; font-weight:bold; font-size:10px; cursor:pointer;">Import Lead</button>`;
      }

      popupDiv.innerHTML = `
        <div style="min-width: 180px; font-family: sans-serif; font-size: 11px;">
          ${photoHtml}
          <div>
            <h4 class="font-extrabold text-sm text-foreground line-clamp-1" style="margin: 0 0 2px 0; font-size:12px; font-weight:800; color:#0f172a;">${biz.name}</h4>
            <p class="text-[10px] text-muted-foreground line-clamp-1" style="margin: 0 0 6px 0; font-size:10px; color:#64748b;">${biz.address}</p>
          </div>
          <div class="space-y-1 text-[11px] text-muted-foreground border-t border-border/80 pt-1.5" style="border-top:1px solid #e2e8f0; padding-top:6px; font-size:11px; color:#475569; line-height: 1.4;">
            <div class="flex justify-between" style="display:flex; justify-content:space-between; margin-bottom:4px;">
              <span>Distance:</span>
              <span class="font-bold text-foreground" style="font-weight:bold; color:#0f172a;">${biz.distance} km</span>
            </div>
            ${phoneHtml}
            ${websiteHtml}
            ${ratingHtml}
          </div>
          <div class="grid grid-cols-3 gap-1 pt-1.5 text-[9px] text-center font-bold" style="display:flex; gap:4px; margin: 6px 0; font-size:9px;">
            <a href="https://www.google.com/maps/dir/?api=1&destination=${biz.latitude},${biz.longitude}" target="_blank" rel="noreferrer" style="flex:1; background:#f1f5f9; color:#1e293b; padding: 4px; border-radius:4px; text-decoration:none; text-align:center; font-weight:bold;">Directions</a>
            <a href="https://www.google.com/maps/@?api=1&map_action=pano&viewpoint=${biz.latitude},${biz.longitude}" target="_blank" rel="noreferrer" style="flex:1; background:#f1f5f9; color:#1e293b; padding: 4px; border-radius:4px; text-decoration:none; text-align:center; font-weight:bold;">Street View</a>
            <a href="${biz.googleMapsUrl || `https://www.google.com/maps/place/?q=place_id:${biz.googlePlaceId}`}" target="_blank" rel="noreferrer" style="flex:1; background:#f1f5f9; color:#1e293b; padding: 4px; border-radius:4px; text-decoration:none; text-align:center; font-weight:bold;">Maps</a>
          </div>
          <div class="pt-1.5" style="margin-top:6px;">
            ${actionButtonHtml}
          </div>
        </div>
      `;

      // Define default Marker with default icon
      const marker = L.marker([biz.latitude, biz.longitude]);
      marker.bindPopup(popupDiv);

      // Hook up dynamic click event for Popup's Import button
      marker.on('popupopen', () => {
        const btn = document.getElementById(`btn-import-${biz.id}`);
        if (btn) {
          btn.onclick = (e) => {
            e.preventDefault();
            btn.innerText = 'Importing...';
            (btn as HTMLButtonElement).disabled = true;
            onImport(biz.id);
          };
        }
      });

      markerClusterGroup.addLayer(marker);
    });

    map.addLayer(markerClusterGroup);

    return () => {
      map.removeLayer(markerClusterGroup);
    };
  }, [map, businesses, importedPlaceIds, onImport]);

  return null;
};

const Search: React.FC = () => {
  const queryClient = useQueryClient();

  // Basic search inputs
  const [category, setCategory] = useState('restaurant');
  const [customCategory, setCustomCategory] = useState('');
  const [isCustomCategory, setIsCustomCategory] = useState(false);
  const [radius, setRadius] = useState(20); // Default radius updated to 20 KM
  const [lat, setLat] = useState<number | null>(null); // No hardcoded fallback coordinates
  const [lng, setLng] = useState<number | null>(null); // No hardcoded fallback coordinates
  const [accuracy, setAccuracy] = useState<number | null>(null);
  const [loadingGps, setLoadingGps] = useState(false);
  const [gpsStatus, setGpsStatus] = useState<'idle' | 'detecting' | 'success' | 'denied'>('idle');
  const [searchTriggered, setSearchTriggered] = useState(false);

  // Address details metadata state
  const [addressDetails, setAddressDetails] = useState<{
    city?: string;
    district?: string;
    state?: string;
    country?: string;
    postalCode?: string;
    timeZone?: string;
  } | null>(null);

  // Fallback Autocomplete suggestion inputs
  const [locationQuery, setLocationQuery] = useState('');
  const [suggestions, setSuggestions] = useState<Array<{ displayName: string; latitude: number; longitude: number }>>([]);
  const [showSuggestions, setShowSuggestions] = useState(false);

  // Client-side filtering controls
  const [filterSearch, setFilterSearch] = useState('');
  const [filterMinRating, setFilterMinRating] = useState(0);
  const [filterOpenNow, setFilterOpenNow] = useState(false);
  const [filterHasWebsite, setFilterHasWebsite] = useState(false);
  const [filterHasPhone, setFilterHasPhone] = useState(false);
  const [filterMaxDistance, setFilterMaxDistance] = useState(50);

  const categories = [
    { value: 'restaurant', label: 'Restaurant' },
    { value: 'cafe', label: 'Cafe' },
    { value: 'bakery', label: 'Bakery' },
    { value: 'hotel', label: 'Hotel' },
    { value: 'resort', label: 'Resort' },
    { value: 'hospital', label: 'Hospital' },
    { value: 'clinic', label: 'Clinic' },
    { value: 'pharmacy', label: 'Pharmacy' },
    { value: 'gym', label: 'Gym' },
    { value: 'school', label: 'School' },
    { value: 'supermarket', label: 'Supermarket' },
    { value: 'electronics', label: 'Electronics Store' },
    { value: 'travel_agency', label: 'Travel Agency' },
    { value: 'custom', label: 'Other (Type Custom Category)' }
  ];

  const radiusOptions = [5, 10, 15, 20, 25, 30, 50]; // Supported radius options

  // Helper function to geocode details
  const fetchGeocodeDetails = async (latitude: number, longitude: number, acc: number = 0) => {
    try {
      const res = await api.get(`/api/location/reverse-geocode`, {
        params: { lat: latitude, lng: longitude, accuracy: acc }
      });
      if (res.data) {
        setAddressDetails(res.data);
      }
    } catch (err) {
      console.error("Geocoding failed", err);
    }
  };

  // Fallback IP Geolocation lookup
  const fetchIpLocationFallback = async (autoSearch = false) => {
    try {
      const response = await fetch('https://ipapi.co/json/');
      if (response.ok) {
        const data = await response.json();
        if (data.latitude && data.longitude) {
          setLat(data.latitude);
          setLng(data.longitude);
          setAccuracy(null);
          setGpsStatus('success');
          setAddressDetails({
            city: data.city || '',
            district: '',
            state: data.region || '',
            country: data.country_name || '',
            postalCode: data.postal || '',
            timeZone: data.timezone || ''
          });
          if (autoSearch) {
            setSearchTriggered(true);
          }
          return;
        }
      }
    } catch (e) {
      console.warn("IP Geolocation fallback failed:", e);
    }
    setGpsStatus('denied');
  };

  // Real-time geolocation watchPosition engine
  const requestGpsLocation = (autoSearch = false) => {
    if (!navigator.geolocation) {
      fetchIpLocationFallback(autoSearch);
      return;
    }
    setLoadingGps(true);
    setGpsStatus('detecting');

    navigator.geolocation.getCurrentPosition(
      (position) => {
        const currentLat = position.coords.latitude;
        const currentLng = position.coords.longitude;
        const currentAcc = position.coords.accuracy;

        setLat(currentLat);
        setLng(currentLng);
        setAccuracy(currentAcc);
        setLoadingGps(false);
        setGpsStatus('success');

        fetchGeocodeDetails(currentLat, currentLng, currentAcc);

        if (autoSearch) {
          setSearchTriggered(true);
        }
      },
      (error) => {
        console.error("GPS fetch error, trying IP fallback...", error);
        setLoadingGps(false);
        fetchIpLocationFallback(autoSearch);
      },
      { enableHighAccuracy: true, timeout: 8000 }
    );
  };

  // Watch position automatically for real-time tracking
  useEffect(() => {
    if (!navigator.geolocation) {
      const fallback = setTimeout(() => { void fetchIpLocationFallback(true); }, 0);
      return () => clearTimeout(fallback);
    }
    const watchId = navigator.geolocation.watchPosition(
      (position) => {
        const currentLat = position.coords.latitude;
        const currentLng = position.coords.longitude;
        const currentAcc = position.coords.accuracy;

        setLat(currentLat);
        setLng(currentLng);
        setAccuracy(currentAcc);
        setGpsStatus('success');

        fetchGeocodeDetails(currentLat, currentLng, currentAcc);
        setSearchTriggered(true);
      },
      (error) => {
        console.warn("watchPosition permission denied/timeout. Trying IP fallback...", error);
        fetchIpLocationFallback(true);
      },
      { enableHighAccuracy: true, timeout: 10000, maximumAge: 0 }
    );

    return () => {
      navigator.geolocation.clearWatch(watchId);
    };
  }, []);

  // Autocomplete suggestion fetch effect
  useEffect(() => {
    if (!locationQuery || locationQuery.length < 3) {
      const clear = setTimeout(() => setSuggestions([]), 0);
      return () => clearTimeout(clear);
    }

    const delayDebounceFn = setTimeout(async () => {
      try {
        const res = await api.get(`/api/location/search`, {
          params: { query: locationQuery }
        });
        setSuggestions(res.data || []);
        setShowSuggestions(true);
      } catch (err) {
        console.error("Autocomplete suggestions failed", err);
      }
    }, 450);

    return () => clearTimeout(delayDebounceFn);
  }, [locationQuery]);

  // Fetch already imported leads to prevent importing duplicates
  interface SearchLead {
    id: string;
    business: {
      googlePlaceId: string;
    };
  }

  interface SearchHistoryItem {
    id: string;
    category: string;
    latitude: number;
    longitude: number;
    radius: number;
    resultsCount: number;
    createdAt: string;
  }

  const { data: leadsList } = useQuery<SearchLead[]>({
    queryKey: ['leads'],
    queryFn: async () => {
      const res = await api.get('/api/lead?pageSize=100');
      return res.data;
    }
  });

  const importedPlaceIds = useMemo(() => {
    return new Set(leadsList?.map((l) => l.business?.googlePlaceId) || []);
  }, [leadsList]);

  // Fetch search history records
  const { data: searchHistory, refetch: refetchHistory } = useQuery<SearchHistoryItem[]>({
    queryKey: ['search-history'],
    queryFn: async () => {
      const res = await api.get('/api/searchhistory');
      return res.data;
    }
  });

  // Delete search history mutation
  const deleteHistoryMutation = useMutation({
    mutationFn: async (id: string) => {
      return await api.delete(`/api/searchhistory/${id}`);
    },
    onSuccess: () => {
      refetchHistory();
    }
  });

  // Re-run history logic
  const handleReRunHistory = (item: SearchHistoryItem) => {
    setLat(item.latitude);
    setLng(item.longitude);
    setRadius(item.radius);
    fetchGeocodeDetails(item.latitude, item.longitude);
    
    // Check if custom category or pre-defined
    const matchedCategory = categories.find(c => c.value === item.category);
    if (matchedCategory) {
      setCategory(item.category);
      setIsCustomCategory(item.category === 'custom');
    } else {
      setCategory('custom');
      setIsCustomCategory(true);
      setCustomCategory(item.category);
    }
    
    setSearchTriggered(true);
    
    setTimeout(() => {
      refetch().then(() => {
        refetchHistory();
      });
    }, 100);
  };

  // Actual search category to send to backend
  const activeSearchCategory = isCustomCategory ? customCategory : category;

  // React Query query for searching nearby businesses
  const { data: businesses, refetch, isFetching, error: apiError } = useQuery<DiscoveredBusiness[]>({
    queryKey: ['nearby-search', activeSearchCategory, lat, lng, radius],
    queryFn: async () => {
      const res = await api.get(`/api/search/nearby`, {
        params: { 
          category: activeSearchCategory, 
          latitude: lat, 
          longitude: lng, 
          radius 
        }
      });
      return res.data;
    },
    enabled: searchTriggered && !!activeSearchCategory && lat !== null && lng !== null
  });

  // Re-fetch on manual search trigger
  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (isCustomCategory && !customCategory.trim()) {
      alert("Please enter a custom category keyword.");
      return;
    }
    setSearchTriggered(true);
    refetch().then(() => {
      refetchHistory();
    });
  };

  // Import lead mutation
  const importMutation = useMutation({
    mutationFn: async (businessId: string) => {
      return await api.post('/api/lead', { businessId });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] });
      queryClient.refetchQueries({ queryKey: ['nearby-search'] });
    }
  });

  const handleImport = (businessId: string) => {
    importMutation.mutate(businessId);
  };

  // Filter business list client-side in real-time
  const filteredBusinesses = useMemo(() => {
    if (!businesses) return [];
    return businesses.filter((biz) => {
      // 1. Search text
      if (filterSearch) {
        const text = filterSearch.toLowerCase();
        const matchName = biz.name?.toLowerCase().includes(text);
        const matchAddress = biz.address?.toLowerCase().includes(text);
        const matchCategory = biz.category?.toLowerCase().includes(text);
        if (!matchName && !matchAddress && !matchCategory) return false;
      }
      // 2. Max distance filter
      if (biz.distance > filterMaxDistance) return false;
      // 3. Min rating filter
      if (biz.rating < filterMinRating) return false;
      // 4. Open Now filter
      if (filterOpenNow) {
        if (biz.openingHours?.toLowerCase() !== 'open now') return false;
      }
      // 5. Has Website filter
      if (filterHasWebsite && !biz.website) return false;
      // 6. Has Phone filter
      if (filterHasPhone && !biz.phone) return false;

      return true;
    });
  }, [businesses, filterSearch, filterMinRating, filterOpenNow, filterHasWebsite, filterHasPhone, filterMaxDistance]);

  // Export handlers
  const triggerBlobDownload = (content: string, contentType: string, filename: string) => {
    const blob = new Blob([content], { type: contentType });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
  };

  const exportToCSV = () => {
    if (!filteredBusinesses.length) return;
    const headers = [
      'Name', 'Category', 'Subcategory', 'Distance (km)', 'Phone', 'Email', 'Website', 
      'Rating', 'Reviews', 'Address', 'Street', 'Area', 'City', 'District', 'State', 
      'Country', 'Postal Code', 'Latitude', 'Longitude', 'Status', 'Opening Hours', 
      'Google Maps Link', 'Photo URL', 'Price Level', 'Description', 'Accessibility Info', 'Place ID'
    ];
    const rows = filteredBusinesses.map(b => [
      b.name,
      b.category,
      b.subcategory || '',
      b.distance,
      b.phone || '',
      b.email || '',
      b.website || '',
      b.rating,
      b.reviewCount,
      b.address || '',
      b.street || '',
      b.area || '',
      b.city || '',
      b.district || '',
      b.state || '',
      b.country || '',
      b.postalCode || '',
      b.latitude,
      b.longitude,
      b.businessStatus || 'OPERATIONAL',
      b.openingHours || '',
      b.googleMapsUrl || '',
      b.primaryPhotoUrl || '',
      b.priceLevel || '',
      b.description || '',
      b.accessibilityInfo || '',
      b.googlePlaceId
    ]);
    const csvContent = "\ufeff" + [headers.join(','), ...rows.map(e => e.map(val => `"${String(val).replace(/"/g, '""')}"`).join(','))].join('\n');
    triggerBlobDownload(csvContent, 'text/csv;charset=utf-8;', `businesses_${activeSearchCategory}_${radius}km.csv`);
  };

  const exportToExcel = () => {
    if (!filteredBusinesses.length) return;
    const headers = [
      'Name', 'Category', 'Subcategory', 'Distance (km)', 'Phone', 'Email', 'Website', 
      'Rating', 'Reviews', 'Address', 'Street', 'Area', 'City', 'District', 'State', 
      'Country', 'Postal Code', 'Latitude', 'Longitude', 'Status', 'Opening Hours', 
      'Google Maps Link', 'Photo URL', 'Price Level', 'Description', 'Accessibility Info', 'Place ID'
    ];
    const rows = filteredBusinesses.map(b => [
      b.name,
      b.category,
      b.subcategory || '',
      b.distance,
      b.phone || '',
      b.email || '',
      b.website || '',
      b.rating,
      b.reviewCount,
      b.address || '',
      b.street || '',
      b.area || '',
      b.city || '',
      b.district || '',
      b.state || '',
      b.country || '',
      b.postalCode || '',
      b.latitude,
      b.longitude,
      b.businessStatus || 'OPERATIONAL',
      b.openingHours || '',
      b.googleMapsUrl || '',
      b.primaryPhotoUrl || '',
      b.priceLevel || '',
      b.description || '',
      b.accessibilityInfo || '',
      b.googlePlaceId
    ]);
    const tsvContent = "\ufeff" + [headers.join('\t'), ...rows.map(e => e.map(val => String(val).replace(/[\t\n\r]/g, " ")).join('\t'))].join('\n');
    triggerBlobDownload(tsvContent, 'application/vnd.ms-excel;charset=utf-8;', `businesses_${activeSearchCategory}_${radius}km.xls`);
  };

  const exportToJSON = () => {
    if (!filteredBusinesses.length) return;
    const content = JSON.stringify(filteredBusinesses, null, 2);
    triggerBlobDownload(content, 'application/json;charset=utf-8;', `businesses_${activeSearchCategory}_${radius}km.json`);
  };

  const exportToPDF = () => {
    if (!filteredBusinesses.length) return;
    const printWindow = window.open('', '_blank');
    if (!printWindow) {
      alert("Please allow popups to export reports.");
      return;
    }

    const htmlContent = `
      <html>
        <head>
          <title>Discovered Businesses Report</title>
          <style>
            body { font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; margin: 30px; color: #1e293b; }
            h1 { font-size: 22px; color: #0f172a; margin-bottom: 5px; font-weight: 800; }
            p { font-size: 12px; color: #64748b; margin-bottom: 25px; }
            table { width: 100%; border-collapse: collapse; margin-top: 15px; font-size: 11px; }
            th, td { border: 1px solid #e2e8f0; padding: 10px; text-align: left; }
            th { background-color: #f8fafc; font-weight: bold; color: #475569; }
            .badge { display: inline-block; padding: 2px 6px; border-radius: 4px; font-size: 9px; font-weight: bold; text-transform: uppercase; }
            .operational { background-color: #dcfce7; color: #15803d; }
            .closed { background-color: #fee2e2; color: #b91c1c; }
          </style>
        </head>
        <body>
          <h1>Local Business Discovery Report</h1>
          <p>Generated: ${new Date().toLocaleString()} | Search parameters: Category <strong>"${escapeHtml(activeSearchCategory)}"</strong>, Center [${lat?.toFixed(6) ?? ''}, ${lng?.toFixed(6) ?? ''}], Radius <strong>${radius} km</strong> | Results Count: ${filteredBusinesses.length}</p>
          <table>
            <thead>
              <tr>
                <th>Business Name</th>
                <th>Category</th>
                <th>Distance</th>
                <th>Phone</th>
                <th>Website</th>
                <th>Rating</th>
                <th>Reviews</th>
                <th>Address</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              ${filteredBusinesses.map(b => `
                <tr>
                  <td><strong>${escapeHtml(b.name)}</strong></td>
                  <td>${escapeHtml(b.category)}</td>
                  <td>${b.distance} km</td>
                  <td>${escapeHtml(b.phone || '-')}</td>
                  <td>${escapeHtml(b.website || '-')}</td>
                  <td>${b.rating > 0 ? b.rating : '-'}</td>
                  <td>${b.reviewCount || '-'}</td>
                  <td>${escapeHtml(b.address || '-')}</td>
                  <td>
                    <span class="badge ${b.businessStatus?.toLowerCase() === 'operational' ? 'operational' : 'closed'}">
                      ${escapeHtml(b.businessStatus || 'Unknown')}
                    </span>
                  </td>
                </tr>
              `).join('')}
            </tbody>
          </table>
          <script>
            window.onload = function() {
              window.print();
              window.close();
            }
          </script>
        </body>
      </html>
    `;
    printWindow.document.write(htmlContent);
    printWindow.document.close();
  };

  return (
    <div className="flex flex-col gap-6 font-sans">
      {/* Top Header Panel */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 bg-card border border-border p-6 rounded-2xl shadow-sm">
        <div>
          <h1 className="text-2xl font-black tracking-tight text-foreground flex items-center gap-2">
            <Compass className="h-6 w-6 text-primary animate-pulse" />
            <span>Local Business Discovery Engine</span>
          </h1>
          <p className="text-sm text-muted-foreground mt-1">
            Detect location and capture nearby businesses instantly. Apply filters and export targets.
          </p>
        </div>

        {/* GPS Status Indicator */}
        <div className="flex items-center gap-3 bg-secondary/40 border border-border/80 px-4 py-2.5 rounded-xl text-sm shrink-0">
          <div className={`h-2.5 w-2.5 rounded-full ${
            gpsStatus === 'success' ? 'bg-emerald-500 animate-ping' :
            gpsStatus === 'detecting' ? 'bg-amber-500 animate-pulse' :
            gpsStatus === 'denied' ? 'bg-rose-500' : 'bg-muted-foreground'
          }`} />
          <span className="font-bold text-foreground capitalize">
            {gpsStatus === 'idle' && 'GPS Ready'}
            {gpsStatus === 'detecting' && 'Detecting GPS Location...'}
            {gpsStatus === 'success' && lat !== null && lng !== null && `GPS Detected: ${lat.toFixed(4)}, ${lng.toFixed(4)}`}
            {gpsStatus === 'denied' && 'GPS Access Denied (Manual Mode)'}
          </span>
          {gpsStatus !== 'detecting' && (
            <button
              onClick={() => requestGpsLocation(false)}
              className="text-xs text-primary hover:underline font-bold flex items-center gap-1 cursor-pointer"
            >
              <Locate className="h-3.5 w-3.5" />
              <span>Retry</span>
            </button>
          )}
        </div>
      </div>

      {/* Main Content Workspace Layout */}
      <div className="grid grid-cols-1 xl:grid-cols-12 gap-6 items-start">
        
        {/* LEFT COLUMN: PARAMETERS AND FILTERS PANEL (xl:col-span-4) */}
        <div className="xl:col-span-4 flex flex-col gap-6">
          
          {/* SEARCH PARAMETERS */}
          <div className="bg-card border border-border rounded-2xl shadow-sm p-6 space-y-5">
            <h2 className="text-md font-bold tracking-tight text-foreground flex items-center gap-2 border-b border-border/80 pb-3">
              <Compass className="h-4.5 w-4.5 text-primary" />
              <span>Discovery Parameters</span>
            </h2>

            <form onSubmit={handleSearchSubmit} className="space-y-4">
              {/* Category Dropdown */}
              <div className="space-y-1">
                <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Category Keyword</label>
                <select
                  value={category}
                  onChange={(e) => {
                    setCategory(e.target.value);
                    setIsCustomCategory(e.target.value === 'custom');
                  }}
                  className="w-full px-3 py-2.5 bg-secondary/50 border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground"
                >
                  {categories.map((c) => (
                    <option key={c.value} value={c.value}>
                      {c.label}
                    </option>
                  ))}
                </select>
              </div>

              {/* Conditional Custom Category Textbox */}
              {isCustomCategory && (
                <div className="space-y-1">
                  <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Type Custom Category</label>
                  <input
                    type="text"
                    value={customCategory}
                    onChange={(e) => setCustomCategory(e.target.value)}
                    placeholder="e.g. travel_agency, pharmacy..."
                    className="w-full px-3 py-2.5 bg-secondary/50 border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground"
                    required
                  />
                </div>
              )}

              {/* Fallback Manual Location Autocomplete Search */}
              <div className="space-y-1 relative">
                <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Target Location (Manual Fallback)</label>
                <input
                  type="text"
                  value={locationQuery}
                  onChange={(e) => setLocationQuery(e.target.value)}
                  placeholder="Type city, state, or postal code..."
                  className="w-full px-3 py-2.5 bg-secondary/50 border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground"
                />
                {/* Autocomplete list */}
                {showSuggestions && suggestions.length > 0 && (
                  <div className="absolute left-0 right-0 mt-1 bg-card border border-border rounded-xl shadow-lg z-50 max-h-48 overflow-y-auto divide-y divide-border/60 text-xs">
                    {suggestions.map((sug, i) => (
                      <div
                        key={i}
                        onClick={() => {
                          setLat(sug.latitude);
                          setLng(sug.longitude);
                          setAccuracy(null); // Manual target overrides accuracy
                          setLocationQuery(sug.displayName);
                          setShowSuggestions(false);
                          // Fetch geocode details for suggestions
                          fetchGeocodeDetails(sug.latitude, sug.longitude);
                        }}
                        className="p-2.5 hover:bg-secondary/40 cursor-pointer text-foreground font-medium"
                      >
                        {sug.displayName}
                      </div>
                    ))}
                  </div>
                )}
              </div>

              {/* Radius Dropdown */}
              <div className="space-y-1">
                <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Search Radius</label>
                <select
                  value={radius}
                  onChange={(e) => setRadius(parseInt(e.target.value))}
                  className="w-full px-3 py-2.5 bg-secondary/50 border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground"
                >
                  {radiusOptions.map((opt) => (
                    <option key={opt} value={opt}>
                      {opt} KM
                    </option>
                  ))}
                </select>
              </div>

              {/* Coordinates Grid */}
              <div className="grid grid-cols-2 gap-3">
                <div className="space-y-1">
                  <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Latitude</label>
                  <input
                    type="number"
                    step="0.000001"
                    value={lat ?? ''}
                    onChange={(e) => {
                      const val = parseFloat(e.target.value);
                      const parsed = isNaN(val) ? null : val;
                      setLat(parsed);
                      if (parsed !== null && lng !== null) {
                        fetchGeocodeDetails(parsed, lng);
                      }
                    }}
                    className="w-full px-3 py-2 bg-secondary/50 border border-border rounded-xl focus:outline-none text-sm text-foreground"
                    required
                  />
                </div>
                <div className="space-y-1">
                  <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Longitude</label>
                  <input
                    type="number"
                    step="0.000001"
                    value={lng ?? ''}
                    onChange={(e) => {
                      const val = parseFloat(e.target.value);
                      const parsed = isNaN(val) ? null : val;
                      setLng(parsed);
                      if (lat !== null && parsed !== null) {
                        fetchGeocodeDetails(lat, parsed);
                      }
                    }}
                    className="w-full px-3 py-2 bg-secondary/50 border border-border rounded-xl focus:outline-none text-sm text-foreground"
                    required
                  />
                </div>
              </div>

              {/* Action Buttons */}
              <button
                type="submit"
                disabled={isFetching || loadingGps}
                className="w-full flex items-center justify-center space-x-2 px-4 py-2.5 bg-primary text-primary-foreground font-bold rounded-xl shadow-lg shadow-primary/20 hover:bg-primary/95 transition-all duration-200 cursor-pointer disabled:opacity-50"
              >
                <SearchIcon className="h-4 w-4" />
                <span>{isFetching ? 'Searching APIs...' : 'Discover Businesses'}</span>
              </button>
            </form>
          </div>

          {/* GEOLOCATION & ADDRESS DETAILS METADATA */}
          <div className="bg-card border border-border rounded-2xl shadow-sm p-6 space-y-4">
            <h2 className="text-md font-bold tracking-tight text-foreground flex items-center gap-2 border-b border-border/80 pb-3">
              <MapPin className="h-4.5 w-4.5 text-primary animate-pulse" />
              <span>Target Location Metadata</span>
            </h2>
            <div className="grid grid-cols-2 gap-x-4 gap-y-2.5 text-xs">
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">City</span>
                <span className="text-foreground font-black truncate">{addressDetails?.city || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">District</span>
                <span className="text-foreground font-black truncate">{addressDetails?.district || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">State</span>
                <span className="text-foreground font-black truncate">{addressDetails?.state || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">Country</span>
                <span className="text-foreground font-black truncate">{addressDetails?.country || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">Postal Code</span>
                <span className="text-foreground font-black truncate">{addressDetails?.postalCode || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">TimeZone</span>
                <span className="text-foreground font-black truncate">{addressDetails?.timeZone || 'Detecting...'}</span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">Accuracy</span>
                <span className="text-foreground font-black truncate">
                  {accuracy ? `±${Math.round(accuracy)}m` : 'Manual Override'}
                </span>
              </div>
              <div className="flex flex-col">
                <span className="text-muted-foreground font-semibold">Active Radius</span>
                <span className="text-foreground font-black truncate">{radius} KM</span>
              </div>
            </div>
          </div>

          {/* REAL-TIME FILTER CONTROLS */}
          <div className="bg-card border border-border rounded-2xl shadow-sm p-6 space-y-4">
            <h2 className="text-md font-bold tracking-tight text-foreground flex items-center gap-2 border-b border-border/80 pb-3">
              <SlidersHorizontal className="h-4.5 w-4.5 text-primary" />
              <span>Live Results Filters</span>
            </h2>

            {/* Keyword Search */}
            <div className="space-y-1">
              <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Keyword Search</label>
              <div className="relative">
                <input
                  type="text"
                  value={filterSearch}
                  onChange={(e) => setFilterSearch(e.target.value)}
                  placeholder="Filter by name or address..."
                  className="w-full pl-9 pr-3 py-2 bg-secondary/50 border border-border rounded-xl focus:outline-none text-sm text-foreground"
                />
                <SearchIcon className="h-4 w-4 text-muted-foreground absolute left-3 top-2.5" />
              </div>
            </div>

            {/* Distance Filter Slider */}
            <div className="space-y-1">
              <div className="flex justify-between items-center text-xs font-extrabold uppercase tracking-wider text-muted-foreground">
                <span>Max Distance</span>
                <span className="text-primary">{filterMaxDistance} KM</span>
              </div>
              <input
                type="range"
                min="1"
                max="50"
                value={filterMaxDistance}
                onChange={(e) => setFilterMaxDistance(parseInt(e.target.value))}
                className="w-full accent-primary bg-secondary h-1.5 rounded-lg cursor-pointer"
              />
            </div>

            {/* Minimum Rating Selector */}
            <div className="space-y-1">
              <label className="text-xs font-extrabold uppercase tracking-wider text-muted-foreground">Minimum Rating</label>
              <div className="flex items-center gap-2">
                {[0, 1, 2, 3, 4, 4.5].map((stars) => (
                  <button
                    key={stars}
                    onClick={() => setFilterMinRating(stars)}
                    className={`px-2 py-1 rounded text-xs font-bold transition ${
                      filterMinRating === stars
                        ? 'bg-primary text-primary-foreground'
                        : 'bg-secondary text-foreground hover:bg-secondary/80'
                    }`}
                  >
                    {stars === 0 ? 'All' : `${stars} ★`}
                  </button>
                ))}
              </div>
            </div>

            {/* Boolean Checkboxes */}
            <div className="space-y-2.5 pt-2">
              <label className="flex items-center gap-2.5 cursor-pointer text-sm">
                <input
                  type="checkbox"
                  checked={filterOpenNow}
                  onChange={(e) => setFilterOpenNow(e.target.checked)}
                  className="rounded border-border text-primary focus:ring-primary h-4 w-4"
                />
                <span className="font-medium text-foreground">Open Now</span>
              </label>

              <label className="flex items-center gap-2.5 cursor-pointer text-sm">
                <input
                  type="checkbox"
                  checked={filterHasWebsite}
                  onChange={(e) => setFilterHasWebsite(e.target.checked)}
                  className="rounded border-border text-primary focus:ring-primary h-4 w-4"
                />
                <span className="font-medium text-foreground">Has Website</span>
              </label>

              <label className="flex items-center gap-2.5 cursor-pointer text-sm">
                <input
                  type="checkbox"
                  checked={filterHasPhone}
                  onChange={(e) => setFilterHasPhone(e.target.checked)}
                  className="rounded border-border text-primary focus:ring-primary h-4 w-4"
                />
                <span className="font-medium text-foreground">Has Phone Number</span>
              </label>
            </div>

            {/* Reset Filters */}
            <button
              onClick={() => {
                setFilterSearch('');
                setFilterMinRating(0);
                setFilterOpenNow(false);
                setFilterHasWebsite(false);
                setFilterHasPhone(false);
                setFilterMaxDistance(50);
              }}
              className="w-full text-xs text-center text-muted-foreground hover:text-primary transition py-1 font-bold mt-2"
            >
              Reset All Filters
            </button>
          </div>

          {/* SEARCH HISTORY PANEL */}
          <div className="bg-card border border-border rounded-2xl shadow-sm p-6 space-y-4">
            <h2 className="text-md font-bold tracking-tight text-foreground flex items-center gap-2 border-b border-border/80 pb-3">
              <Compass className="h-4.5 w-4.5 text-primary" />
              <span>Search History</span>
            </h2>

            {searchHistory && searchHistory.length > 0 ? (
              <div className="space-y-3 max-h-[300px] overflow-y-auto pr-1">
                {searchHistory.map((item) => (
                  <div key={item.id} className="p-3 bg-secondary/30 border border-border rounded-xl flex flex-col gap-1.5 hover:bg-secondary/50 transition">
                    <div className="flex justify-between items-start">
                      <span className="font-extrabold text-sm capitalize text-foreground">{item.category}</span>
                      <span className="text-[10px] text-muted-foreground">{new Date(item.createdAt).toLocaleDateString()}</span>
                    </div>
                    <div className="text-[11px] text-muted-foreground flex flex-col">
                      <span>Coords: {item.latitude.toFixed(4)}, {item.longitude.toFixed(4)}</span>
                      <span>Radius: {item.radius} km | Results: <strong className="text-foreground">{item.resultsCount}</strong></span>
                    </div>
                    <div className="flex gap-2.5 mt-1 border-t border-border/50 pt-2">
                      <button
                        onClick={() => handleReRunHistory(item)}
                        className="text-[11px] text-primary hover:underline font-bold cursor-pointer"
                      >
                        Re-run search
                      </button>
                      <button
                        onClick={() => deleteHistoryMutation.mutate(item.id)}
                        disabled={deleteHistoryMutation.isPending}
                        className="text-[11px] text-rose-500 hover:underline font-bold cursor-pointer ml-auto"
                      >
                        Clear
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            ) : (
              <p className="text-xs text-muted-foreground text-center py-4">No search history logged yet.</p>
            )}
          </div>
        </div>


        {/* RIGHT COLUMN: INTERACTIVE MAP & TABLE (xl:col-span-8) */}
        <div className="xl:col-span-8 flex flex-col gap-6">
          
          {/* MAP WRAPPER CARD */}
          <div className="bg-card border border-border rounded-2xl shadow-sm overflow-hidden flex flex-col h-[400px]">
            <div className="bg-secondary/30 px-5 py-3 border-b border-border flex items-center justify-between">
              <span className="text-sm font-bold text-foreground">Spatial Coverage Map</span>
              <div className="text-xs text-muted-foreground flex gap-3">
                <span className="flex items-center gap-1">
                  <span className="h-2 w-2 rounded-full bg-rose-500" />
                  Search Center
                </span>
                <span className="flex items-center gap-1">
                  <span className="h-2 w-2 rounded-full bg-blue-500" />
                  Business Markers
                </span>
              </div>
            </div>

            <div className="flex-1 w-full z-0 relative">
              {lat !== null && lng !== null ? (
                <MapContainer
                  center={[lat, lng]}
                  zoom={12}
                  style={{ height: '100%', width: '100%' }}
                >
                  <TileLayer
                    attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
                    url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
                  />

                  <ChangeMapView center={[lat, lng]} radius={radius} />

                  {/* Radius Circle Indicator */}
                  <Circle
                    center={[lat, lng]}
                    radius={radius * 1000}
                    pathOptions={{ 
                      fillColor: 'var(--primary)', 
                      fillOpacity: 0.08, 
                      color: 'hsl(var(--primary))', 
                      weight: 1.5,
                      dashArray: '4, 4'
                    }}
                  />

                  {/* Search Center coordinate marker (Animated Pulse Icon) */}
                  <Marker position={[lat, lng]} icon={AnimatedPulseIcon}>
                    <Popup>
                      <div className="p-1 font-sans text-xs">
                        <span className="font-extrabold text-rose-500">Search Origin</span>
                        <p className="text-[10px] text-muted-foreground mt-0.5">{lat.toFixed(6)}, {lng.toFixed(6)}</p>
                      </div>
                    </Popup>
                  </Marker>

                  {/* Clustered Business Markers */}
                  <MarkerCluster
                    businesses={filteredBusinesses}
                    importedPlaceIds={importedPlaceIds}
                    onImport={handleImport}
                  />

                </MapContainer>
              ) : (
                <div className="h-full w-full flex flex-col items-center justify-center bg-secondary/20 text-muted-foreground p-6 text-center gap-3">
                  <Compass className="h-10 w-10 text-rose-500 animate-bounce" />
                  <div className="space-y-1">
                    <span className="text-sm font-extrabold text-foreground">Location Access Required</span>
                    <p className="text-xs max-w-sm">
                      Please enable GPS/location services in your browser or search for a city/address using the manual lookup box to load the interactive map and discovery results.
                    </p>
                  </div>
                  {gpsStatus === 'detecting' && (
                    <span className="text-[11px] text-amber-500 animate-pulse font-bold">Attempting automated GPS/IP location lock...</span>
                  )}
                </div>
              )}
            </div>
          </div>

          {/* TABLE OF BUSINESS RESULTS */}
          <div className="bg-card border border-border rounded-2xl shadow-sm p-6 flex flex-col gap-4">
            
            {/* Table Header and Exporters Panel */}
            <div className="flex flex-col md:flex-row items-start md:items-center justify-between gap-4 border-b border-border pb-4">
              <div>
                <h3 className="text-md font-bold tracking-tight text-foreground">
                  Discovered Businesses ({filteredBusinesses.length} results)
                </h3>
                <p className="text-xs text-muted-foreground mt-0.5">
                  Showing businesses matching active query and live filters.
                </p>
              </div>

              {/* EXPORT ACTION BUTTONS */}
              <div className="flex flex-wrap items-center gap-2">
                <button
                  onClick={exportToCSV}
                  disabled={!filteredBusinesses.length}
                  className="flex items-center gap-1.5 px-3 py-1.5 bg-secondary hover:bg-secondary/80 text-foreground font-bold text-xs rounded-lg border border-border cursor-pointer transition disabled:opacity-50"
                >
                  <Download className="h-3.5 w-3.5" />
                  <span>CSV</span>
                </button>
                <button
                  onClick={exportToExcel}
                  disabled={!filteredBusinesses.length}
                  className="flex items-center gap-1.5 px-3 py-1.5 bg-secondary hover:bg-secondary/80 text-foreground font-bold text-xs rounded-lg border border-border cursor-pointer transition disabled:opacity-50"
                >
                  <FileSpreadsheet className="h-3.5 w-3.5 text-emerald-500" />
                  <span>Excel</span>
                </button>
                <button
                  onClick={exportToJSON}
                  disabled={!filteredBusinesses.length}
                  className="flex items-center gap-1.5 px-3 py-1.5 bg-secondary hover:bg-secondary/80 text-foreground font-bold text-xs rounded-lg border border-border cursor-pointer transition disabled:opacity-50"
                >
                  <FileJson className="h-3.5 w-3.5 text-amber-500" />
                  <span>JSON</span>
                </button>
                <button
                  onClick={exportToPDF}
                  disabled={!filteredBusinesses.length}
                  className="flex items-center gap-1.5 px-3 py-1.5 bg-primary hover:bg-primary/95 text-primary-foreground font-bold text-xs rounded-lg shadow-sm cursor-pointer transition disabled:opacity-50"
                >
                  <FileText className="h-3.5 w-3.5" />
                  <span>Export PDF</span>
                </button>
              </div>
            </div>

            {/* Error States */}
            {apiError && (
              <div className="bg-rose-500/10 border border-rose-500/20 text-rose-500 p-4 rounded-xl text-sm">
                <strong>API Request Failed:</strong> {apiError.message || "Quota exceeded or connection error."}
              </div>
            )}

            {/* Responsive Table Grid */}
            <div className="overflow-x-auto border border-border rounded-xl">
              <table className="w-full text-left text-sm border-collapse">
                <thead className="bg-secondary/35 text-xs font-extrabold uppercase tracking-wider text-muted-foreground border-b border-border">
                  <tr>
                    <th className="p-3">Business Name</th>
                    <th className="p-3">Category</th>
                    <th className="p-3">Distance</th>
                    <th className="p-3">Phone</th>
                    <th className="p-3">Website</th>
                    <th className="p-3">Rating</th>
                    <th className="p-3">Address</th>
                    <th className="p-3">Status</th>
                    <th className="p-3 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border/80">
                  {isFetching ? (
                    <tr>
                      <td colSpan={9} className="p-8 text-center text-muted-foreground text-xs animate-pulse">
                        Querying live locations database... Please wait.
                      </td>
                    </tr>
                  ) : filteredBusinesses.length === 0 ? (
                    <tr>
                      <td colSpan={9} className="p-8 text-center text-muted-foreground text-xs">
                        {businesses ? "No businesses match current filter values." : "Click Discovery Parameters and search."}
                      </td>
                    </tr>
                  ) : (
                    filteredBusinesses.map((biz) => {
                      const isImported = importedPlaceIds.has(biz.googlePlaceId);
                      return (
                        <tr key={biz.googlePlaceId} className="hover:bg-secondary/15 transition-all text-xs">
                          {/* Name / Thumbnail */}
                          <td className="p-3 font-semibold text-foreground">
                            <div className="flex items-center gap-2">
                              {biz.primaryPhotoUrl ? (
                                <img src={biz.primaryPhotoUrl} alt="" className="h-7 w-7 rounded object-cover border border-border" />
                              ) : (
                                <div className="h-7 w-7 rounded bg-secondary flex items-center justify-center text-[10px] text-muted-foreground uppercase font-black">
                                  {biz.name.substring(0, 2)}
                                </div>
                              )}
                              <span className="line-clamp-1">{biz.name}</span>
                            </div>
                          </td>
                          <td className="p-3 capitalize">{biz.category.replace('_', ' ')}</td>
                          <td className="p-3 font-bold text-foreground">{biz.distance} km</td>
                          <td className="p-3 font-medium">{biz.phone || <span className="text-muted-foreground">-</span>}</td>
                          <td className="p-3">
                            {biz.website ? (
                              <a
                                href={biz.website}
                                target="_blank"
                                rel="noreferrer"
                                className="text-primary hover:underline flex items-center gap-1"
                              >
                                <Globe className="h-3.5 w-3.5" />
                                <span className="hidden md:inline">Visit</span>
                              </a>
                            ) : (
                              <span className="text-muted-foreground">-</span>
                            )}
                          </td>
                          <td className="p-3">
                            {biz.rating > 0 ? (
                              <div className="flex items-center gap-1">
                                <span className="font-bold text-foreground">{biz.rating}</span>
                                <span className="text-muted-foreground text-[10px]">({biz.reviewCount})</span>
                              </div>
                            ) : (
                              <span className="text-muted-foreground">-</span>
                            )}
                          </td>
                          <td className="p-3 text-muted-foreground">
                            <span className="line-clamp-1" title={biz.address}>{biz.address}</span>
                          </td>
                          <td className="p-3">
                            <span className={`inline-flex px-1.5 py-0.5 rounded text-[9px] font-black uppercase tracking-wider ${
                              biz.businessStatus?.toLowerCase() === 'operational' || !biz.businessStatus
                                ? 'bg-emerald-500/10 text-emerald-500'
                                : 'bg-rose-500/10 text-rose-500'
                            }`}>
                              {biz.businessStatus || 'operational'}
                            </span>
                          </td>
                          <td className="p-3 text-right">
                            <div className="flex items-center justify-end gap-1.5">
                              {/* Directions link */}
                              <a
                                href={`https://www.google.com/maps/dir/?api=1&destination=${biz.latitude},${biz.longitude}`}
                                target="_blank"
                                rel="noreferrer"
                                className="px-2.5 py-1 bg-secondary text-foreground hover:bg-secondary/80 rounded font-bold transition text-[10px]"
                                title="Directions"
                              >
                                Directions
                              </a>

                              {/* Import lead button */}
                              {isImported ? (
                                <span className="px-2.5 py-1 bg-emerald-500/10 text-emerald-500 rounded font-bold border border-emerald-500/20 text-[10px] inline-flex items-center gap-0.5">
                                  <CheckCircle2 className="h-3 w-3" />
                                  <span>In CRM</span>
                                </span>
                              ) : (
                                <button
                                  onClick={() => handleImport(biz.id)}
                                  disabled={importMutation.isPending}
                                  className="px-2.5 py-1 bg-primary text-primary-foreground hover:bg-primary/95 font-bold rounded shadow-sm transition text-[10px] cursor-pointer disabled:opacity-50"
                                >
                                  {importMutation.isPending && importMutation.variables === biz.id ? '...' : 'Import'}
                                </button>
                              )}
                            </div>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>

        </div>

      </div>
    </div>
  );
};

export default Search;
