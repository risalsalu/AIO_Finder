const { haversineDistance } = require('./gpsService');

function deduplicateBusinesses(rawList, logger) {
    const deduplicated = [];
    let dupsMerged = 0;

    for (const b of rawList) {
        let isDup = false;
        for (const existing of deduplicated) {
            if (b.providerId === existing.providerId) {
                isDup = true;
                break;
            }
            const nameB = b.name.toLowerCase().replace(/[^a-z0-9]/g, '');
            const nameE = existing.name.toLowerCase().replace(/[^a-z0-9]/g, '');
            const d = haversineDistance(b.latitude, b.longitude, existing.latitude, existing.longitude);
            if (nameB === nameE && d < 0.08) {
                isDup = true;
                dupsMerged++;
                if (logger) {
                    logger.duplicate(`Merged duplicate: "${b.name}" with existing "${existing.name}" at distance ${d.toFixed(3)} KM.`);
                }
                if (existing.phoneRaw === 'Not Available' && b.phoneRaw !== 'Not Available') existing.phoneRaw = b.phoneRaw;
                if (existing.website === 'Not Available' && b.website !== 'Not Available') existing.website = b.website;
                break;
            }
        }
        if (!isDup) deduplicated.push(b);
    }
    
    if (logger) {
        logger.info(`Deduplication finished. Merged ${dupsMerged} duplicates.`);
    }

    return deduplicated;
}

module.exports = {
    deduplicateBusinesses
};
