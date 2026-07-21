module.exports = {
    DEFAULT_LAT: 9.9406,
    DEFAULT_LNG: 76.2653,
    DEFAULT_RADIUS_KM: 5.0,
    OVERPASS_MIRRORS: [
        'https://overpass-api.de/api/interpreter',
        'https://lz4.overpass-api.de/api/interpreter',
        'https://z.overpass-api.de/api/interpreter',
        'https://overpass.kumi.systems/api/interpreter'
    ],
    FETCH_TIMEOUT_MS: 15000,
    MAX_ATTEMPTS: 4,
    BACKOFF_MS: 3000,
    NOMINATIM_USER_AGENT: 'LocalLeadAi/1.0 (contact@localleadai.com)'
};
