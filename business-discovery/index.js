const fs = require('fs');
const path = require('path');
const readline = require('readline');
const config = require('./common/config');

const DOMAINS_DIR = path.join(__dirname, 'domains');

const domains = fs.readdirSync(DOMAINS_DIR).filter(f => {
    return fs.statSync(path.join(DOMAINS_DIR, f)).isDirectory();
});

function parseArgs() {
    const args = process.argv.slice(2);
    const parsed = {};
    for (let i = 0; i < args.length; i++) {
        if (args[i].startsWith('--')) {
            const key = args[i].slice(2);
            const val = args[i + 1];
            parsed[key] = val;
            i++;
        }
    }
    return parsed;
}

async function runInteractive() {
    console.log('\n======================================================');
    console.log('   BUSINESS DISCOVERY PLATFORM - MODULAR SYSTEM');
    console.log('======================================================\n');
    console.log('Available Business Domains:');
    
    domains.forEach((d, idx) => {
        const num = String(idx + 1).padStart(2, ' ');
        const name = d.split('-').map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
        console.log(`  [${num}] ${name} (${d})`);
    });

    const rl = readline.createInterface({
        input: process.stdin,
        output: process.stdout
    });

    const askQuestion = (query) => new Promise((resolve) => rl.question(query, resolve));

    try {
        const choice = await askQuestion('\nSelect Domain Number or Name: ');
        let selectedDomain = null;

        if (isNaN(choice)) {
            const term = choice.trim().toLowerCase();
            selectedDomain = domains.find(d => d === term || d.replace(/-/g, '') === term.replace(/\s+/g, ''));
        } else {
            const idx = parseInt(choice, 10) - 1;
            if (idx >= 0 && idx < domains.length) {
                selectedDomain = domains[idx];
            }
        }

        if (!selectedDomain) {
            console.error('Invalid domain selected. Exiting.');
            rl.close();
            return;
        }

        const latInput = await askQuestion(`Enter Latitude (default: ${config.DEFAULT_LAT}): `);
        const lat = latInput.trim() ? parseFloat(latInput) : config.DEFAULT_LAT;

        const lngInput = await askQuestion(`Enter Longitude (default: ${config.DEFAULT_LNG}): `);
        const lng = lngInput.trim() ? parseFloat(lngInput) : config.DEFAULT_LNG;

        const radiusInput = await askQuestion(`Enter Search Radius in KM (default: ${config.DEFAULT_RADIUS_KM}): `);
        const radius = radiusInput.trim() ? parseFloat(radiusInput) : config.DEFAULT_RADIUS_KM;

        rl.close();

        await executeSearch(selectedDomain, lat, lng, radius);

    } catch (e) {
        console.error('Error during interaction:', e.message);
        rl.close();
    }
}

async function executeSearch(domainId, lat, lng, radius) {
    const scraperPath = path.join(DOMAINS_DIR, domainId, 'scraper', 'index.js');
    if (!fs.existsSync(scraperPath)) {
        console.error(`Scraper orchestrator not found for domain: ${domainId} at ${scraperPath}`);
        return;
    }

    console.log(`\nStarting Business Discovery for domain: "${domainId}"`);
    console.log(`GPS Location: (${lat}, ${lng}) | Radius: ${radius} KM\n`);

    try {
        const { runSearch } = require(scraperPath);
        const results = await runSearch(lat, lng, radius);
        console.log(`\n======================================================`);
        console.log(`🎉 Pipeline execution succeeded for domain: ${domainId}`);
        console.log(`📈 Cleaned businesses discovered & verified: ${results.length}`);
        console.log(`📁 Files generated in domains/${domainId}/`);
        console.log(`======================================================\n`);
    } catch (e) {
        console.error(`\n❌ Scraper execution failed for domain "${domainId}":`, e.message);
    }
}

async function main() {
    const parsedArgs = parseArgs();

    if (parsedArgs.domain) {
        // CLI Arguments Mode
        const domainId = parsedArgs.domain.toLowerCase();
        if (!domains.includes(domainId)) {
            console.error(`Error: Domain "${domainId}" is invalid. Choose one of: ${domains.join(', ')}`);
            process.exit(1);
        }
        const lat = parsedArgs.lat ? parseFloat(parsedArgs.lat) : config.DEFAULT_LAT;
        const lng = parsedArgs.lng ? parseFloat(parsedArgs.lng) : config.DEFAULT_LNG;
        const radius = parsedArgs.radius ? parseFloat(parsedArgs.radius) : config.DEFAULT_RADIUS_KM;

        await executeSearch(domainId, lat, lng, radius);
    } else {
        // Interactive Mode
        await runInteractive();
    }
}

main();
