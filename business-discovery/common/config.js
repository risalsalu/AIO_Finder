module.exports = {
    DEFAULT_LAT: 9.9406,
    DEFAULT_LNG: 76.2653,
    DEFAULT_RADIUS_KM: 5.0,
    OVERPASS_MIRRORS: [
        'https://maps.vk.com/osm/tools/overpass/api/interpreter',
        'https://overpass.private.coffee/api/interpreter'
    ],
    FETCH_TIMEOUT_MS: 15000,
    MAX_ATTEMPTS: 4,
    BACKOFF_MS: 3000,
    NOMINATIM_USER_AGENT: 'LocalLeadAi/1.0 (contact@localleadai.com)'
};
