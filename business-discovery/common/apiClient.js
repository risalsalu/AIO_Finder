const config = require('./config');

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function fetchOverpassData(queryStr, logger) {
    const endpoints = config.OVERPASS_MIRRORS;

    for (let attempt = 1; attempt <= config.MAX_ATTEMPTS; attempt++) {
        for (const ep of endpoints) {
            try {
                if (logger) logger.api(`[Attempt ${attempt}] Trying Overpass mirror: ${ep}...`);
                const url = `${ep}?data=${encodeURIComponent(queryStr)}`;
                
                const controller = new AbortController();
                const timeoutId = setTimeout(() => controller.abort(), config.FETCH_TIMEOUT_MS);

                const res = await fetch(url, { 
                    headers: { 'User-Agent': config.NOMINATIM_USER_AGENT },
                    signal: controller.signal
                });
                clearTimeout(timeoutId);

                if (res.status === 429) {
                    if (logger) logger.api(`Mirror ${ep} returned 429 rate limit. Backing off for 3 seconds...`);
                    await sleep(3000);
                    continue;
                }

                if (res.ok) {
                    const data = await res.json();
                    if (data.elements) {
                        if (logger) logger.info(`Successfully fetched ${data.elements.length} elements from ${ep}`);
                        return data.elements;
                    }
                } else {
                    if (logger) logger.error(`Mirror ${ep} returned status ${res.status}`);
                }
            } catch (e) {
                if (logger) logger.error(`Mirror ${ep} failed or timed out: ${e.message}`);
            }
            await sleep(1500); // Wait between different mirrors
        }
        if (logger) logger.info(`All mirrors failed in attempt ${attempt}. Waiting 4 seconds before next attempt...`);
        await sleep(4000);
    }
    return [];
}

module.exports = {
    fetchOverpassData
};
