const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const domains = path.resolve(__dirname, '../domains');
for (const domain of fs.readdirSync(domains)) {
    test(`${domain}: missing provider data is never invented`, async () => {
        const filename = path.join(domains, domain, 'scraper/index.js');
        if (!fs.existsSync(filename)) return;
        const module = { exports: {} };
        const localRequire = (name) => {
            if (name === 'fs') return { mkdirSync() {}, writeFileSync() {} };
            if (name.endsWith('/apiClient')) return { fetchOverpassData: async () => [
                { type: 'node', id: 123, lat: 51.5, lon: -0.12, tags: { name: 'Provider Business' } }
            ] };
            if (name.endsWith('/logger')) return { DomainLogger: class { info() {} validation() {} duplicate() {} } };
            if (name.endsWith('/exporter')) return new Proxy({}, { get: () => () => '' });
            return require(name.startsWith('.') ? path.resolve(path.dirname(filename), name) : name);
        };
        vm.runInNewContext(fs.readFileSync(filename, 'utf8'), { require: localRequire, module, __dirname: path.dirname(filename), console }, { filename });
        const results = await module.exports.runSearch(51.5, -0.12, 5);
        assert.equal(results.length, 1);
        const business = results[0];
        assert.equal(business.rating, null);
        assert.equal(business.reviewCount, null);
        assert.equal(business.city, null);
        assert.equal(business.postalCode, null);
        assert.equal(business.fullAddress, 'Not available from provider');
        assert.equal(business.businessStatus, 'Unknown');
        assert.equal(business.isAddressValid, false);
    });
}
