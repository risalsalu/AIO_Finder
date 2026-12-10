const fs = require('fs');
const path = require('path');
const { fetchOverpassData } = require('../../../common/apiClient');
const { haversineDistance } = require('../../../common/gpsService');
const { deduplicateBusinesses } = require('../../../common/deduplication');
const { validatePhone, validateAddress } = require('../../../common/validation');
const { generateCsv, generateExcelXml, generatePdfReport, writeReports, writeReportsAndExports } = require('../../../common/exporter');
const { DomainLogger } = require('../../../common/logger');

async function runSearch(lat, lng, radiusKm) {
    const domainPath = path.resolve(__dirname, '..');
    const logger = new DomainLogger(path.join(domainPath, 'logs'));
    logger.info('Initializing discovery pipeline for: Coaching & Training Centers');

    // 1. Prepare Overpass query
    const osmFilter = `node(around:RADIUS,LAT,LNG)["amenity"="education_centre"]; way(around:RADIUS,LAT,LNG)["amenity"="education_centre"];`.replace(/RADIUS/g, Math.round(radiusKm * 1000)).replace(/LAT/g, lat).replace(/LNG/g, lng);
    const query = `[out:json][timeout:35]; ( ${osmFilter} ); out center;`;

    logger.info('Querying OpenStreetMap Overpass API...');
    const elements = await fetchOverpassData(query, logger);
    logger.info(`Retrieved ${elements.length} raw spatial elements.`);

    const rawList = [];
    for (const el of elements) {
        const tags = el.tags || {};
        let name = tags.name || tags['name:en'] || tags.brand;
        
        let elLat = 0, elLng = 0;
        if (el.type === 'node') {
            elLat = el.lat;
            elLng = el.lon;
        } else if (el.center) {
            elLat = el.center.lat;
            elLng = el.center.lon;
        } else continue;

        const dist = haversineDistance(lat, lng, elLat, elLng);
        if (dist > radiusKm) continue;

        if (!name) {
            if (tags.amenity) name = tags.amenity.toUpperCase() + ' Facility';
            else if (tags.shop) name = tags.shop.toUpperCase() + ' Outlet';
            else if (tags.tourism) name = tags.tourism.toUpperCase() + ' Lodging';
            else name = 'Independent Coaching & Training Centers Place';
        }

        const osmId = `osm-${el.type}-${el.id}`;
        const phoneRaw = tags.phone || tags['contact:phone'] || tags.mobile || tags['contact:mobile'] || 'Not Available';
        const website = tags.website || tags['contact:website'] || tags.url || tags['contact:url'] || 'Not Available';
        const openingHours = tags.opening_hours || 'Not Available';

        // Preserve missing provider data; never infer a city, postcode, or rating.
        const area = tags['addr:suburb'] || tags['addr:district'] || tags['addr:neighbourhood'] || tags['addr:place'] || null;
        const city = tags['addr:city'] || null;
        const district = tags['addr:state_district'] || null;
        const state = tags['addr:state'] || null;
        const postalCode = tags['addr:postcode'] || null;
        const street = tags['addr:street'] ? [tags['addr:housenumber'], tags['addr:street']].filter(Boolean).join(' ') : null;
        const fullAddress = [street, area, city, district, state, postalCode, tags['addr:country']].filter(Boolean).join(', ') || 'Not available from provider';

        rawList.push({
            providerId: osmId,
            name: name.trim(),
            category: 'Coaching & Training Centers',
            subcategory: tags.shop || tags.amenity || tags.tourism || 'General Coaching & Training Centers',
            fullAddress,
            street,
            area,
            city,
            district,
            state,
            postalCode,
            latitude: Number(elLat.toFixed(6)),
            longitude: Number(elLng.toFixed(6)),
            distanceKm: Number(dist.toFixed(2)),
            phoneRaw,
            website,
            rating: null,
            reviewCount: null,
            openingHours,
            mapsUrl: `https://www.google.com/maps/place/?q=${elLat},${elLng}`,
            businessStatus: tags['business:status'] || 'Unknown'
        });
    }

    logger.info(`Extracted ${rawList.length} raw matches within radius.`);

    // 2. Deduplicate
    const uniqueList = deduplicateBusinesses(rawList, logger);

    // 3. Validate & format
    const validatedList = uniqueList.map((b, idx) => {
        const phoneVal = validatePhone(b.phoneRaw);
        const addrVal = validateAddress(b);
        if (!phoneVal.isValid) {
            logger.validation(`Invalid phone format for "${b.name}": ${b.phoneRaw}`);
        }
        if (!addrVal.isValid) {
            logger.validation(`Incomplete address details for "${b.name}"`);
        }
        return {
            slNo: idx + 1,
            businessName: b.name,
            category: b.category,
            subcategory: b.subcategory,
            fullAddress: b.fullAddress,
            area: b.area,
            city: b.city,
            district: b.district,
            state: b.state,
            postalCode: b.postalCode,
            latitude: b.latitude,
            longitude: b.longitude,
            distanceKm: b.distanceKm,
            phone: phoneVal.formattedPhone,
            phoneStatus: phoneVal.type,
            isPhoneValid: phoneVal.isValid,
            website: b.website,
            rating: b.rating,
            reviewCount: b.reviewCount,
            openingHours: b.openingHours,
            providerId: b.providerId,
            mapsUrl: b.mapsUrl,
            businessStatus: b.businessStatus,
            addressValidationStatus: addrVal.status,
            isAddressValid: addrVal.isValid
        };
    });

    // 4. Save to data/
    const dataDir = path.join(domainPath, 'data');
    fs.mkdirSync(dataDir, { recursive: true });
    fs.writeFileSync(path.join(dataDir, 'clean.json'), JSON.stringify(validatedList, null, 2), 'utf8');
    fs.writeFileSync(path.join(dataDir, 'clean.csv'), generateCsv(validatedList), 'utf8');
    fs.writeFileSync(path.join(dataDir, 'master.xlsx'), generateExcelXml(validatedList, 'Coaching & Training Centers'), 'utf8');
    logger.info('Successfully populated cleaned datasets to data/.');

    // 5. Generate exports/
    const exportsDir = path.join(domainPath, 'exports');
    fs.mkdirSync(exportsDir, { recursive: true });
    fs.writeFileSync(path.join(exportsDir, 'Coaching & Training Centers.json'), JSON.stringify(validatedList, null, 2), 'utf8');
    fs.writeFileSync(path.join(exportsDir, 'Coaching & Training Centers.csv'), generateCsv(validatedList), 'utf8');
    fs.writeFileSync(path.join(exportsDir, 'Coaching & Training Centers.xlsx'), generateExcelXml(validatedList, 'Coaching & Training Centers'), 'utf8');
    fs.writeFileSync(path.join(exportsDir, 'Coaching & Training Centers.pdf'), generatePdfReport(validatedList, 'Coaching & Training Centers', lat, lng), 'utf8');
    logger.info('Successfully generated multi-format file exports to exports/.');

    // 6. Write reports/
    writeReports(validatedList, 'Coaching & Training Centers', domainPath, lat, lng, rawList.length);
    writeReportsAndExports(validatedList, 'coaching-centers', 'Coaching & Training Centers', lat, lng, rawList.length);
    logger.info('Successfully generated domain reports to reports/.');
    logger.info('Discovery and processing pipeline complete!');
    return validatedList;
}

module.exports = { runSearch };
