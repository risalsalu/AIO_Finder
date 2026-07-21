const fs = require('fs');
const path = require('path');

const REPORTS_DIR = __dirname;

// Domain mapping based on filename prefixes
const DOMAIN_MAP = {
    'healthcare': 'healthcare',
    'fitness': 'gyms',
    'food': 'restaurants',
    'grocery': 'supermarkets',
    'travel': 'travel',
    'realestate': 'real-estate',
    'education': 'schools',
    'beauty': 'salons',
    'hotel': 'hotels'
};

function ensureDir(dir) {
    if (!fs.existsSync(dir)) {
        fs.mkdirSync(dir, { recursive: true });
    }
}

function archiveExisting(targetFile, archiveDir) {
    if (fs.existsSync(targetFile)) {
        ensureDir(archiveDir);
        const ext = path.extname(targetFile);
        const base = path.basename(targetFile, ext);
        const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
        const archivedName = `${base}_${timestamp}${ext}`;
        fs.renameSync(targetFile, path.join(archiveDir, archivedName));
    }
}

function copyOrMove(src, dest, archiveDir) {
    if (!fs.existsSync(src)) return;
    archiveExisting(dest, archiveDir);
    fs.copyFileSync(src, dest);
}

function runReorganization() {
    console.log('Scanning reports folder for files to reorganize...');
    const files = fs.readdirSync(REPORTS_DIR);

    for (const file of files) {
        const filePath = path.join(REPORTS_DIR, file);
        if (fs.statSync(filePath).isDirectory()) continue;

        const nameLower = file.toLowerCase();
        let matchedDomain = null;

        // Try to match domain from filename
        for (const [key, domain] of Object.entries(DOMAIN_MAP)) {
            if (nameLower.includes(key)) {
                matchedDomain = domain;
                break;
            }
        }

        if (!matchedDomain) {
            // Default generic reports or unmatched files to misc
            if (nameLower.endsWith('.md') || nameLower.endsWith('.csv') || nameLower.endsWith('.xls') || nameLower.endsWith('.pdf')) {
                matchedDomain = 'misc';
            } else {
                continue;
            }
        }

        const domainDir = path.join(REPORTS_DIR, matchedDomain);
        const excelDir = path.join(domainDir, 'excel');
        const pdfDir = path.join(domainDir, 'pdf');
        const csvDir = path.join(domainDir, 'csv');
        const jsonDir = path.join(domainDir, 'json');
        const logsDir = path.join(domainDir, 'logs');
        const archiveDir = path.join(domainDir, 'archive');

        ensureDir(excelDir);
        ensureDir(pdfDir);
        ensureDir(csvDir);
        ensureDir(jsonDir);
        ensureDir(logsDir);
        ensureDir(archiveDir);

        if (nameLower.endsWith('.csv')) {
            copyOrMove(filePath, path.join(csvDir, 'Business_Directory.csv'), archiveDir);
        } else if (nameLower.endsWith('.xls') || nameLower.endsWith('.xlsx')) {
            const ext = nameLower.endsWith('.xls') ? '.xls' : '.xlsx';
            copyOrMove(filePath, path.join(excelDir, `Business_Directory${ext}`), archiveDir);
            copyOrMove(filePath, path.join(excelDir, `Search_Summary${ext}`), archiveDir);
            copyOrMove(filePath, path.join(excelDir, `Statistics${ext}`), archiveDir);
        } else if (nameLower.endsWith('.pdf')) {
            copyOrMove(filePath, path.join(pdfDir, 'Business_Report.pdf'), archiveDir);
            copyOrMove(filePath, path.join(pdfDir, 'Search_Report.pdf'), archiveDir);
            copyOrMove(filePath, path.join(pdfDir, 'Validation_Report.pdf'), archiveDir);
        } else if (nameLower.endsWith('.json')) {
            copyOrMove(filePath, path.join(jsonDir, 'Business_Directory.json'), archiveDir);
        } else if (nameLower.endsWith('.md')) {
            // Map reports to logs
            let logName = 'Search.log';
            if (nameLower.startsWith('quality_report')) logName = 'Validation.log';
            else if (nameLower.startsWith('search_statistics')) logName = 'API.log';
            else if (nameLower.startsWith('business_directory')) logName = 'Search.log';
            
            copyOrMove(filePath, path.join(logsDir, logName), archiveDir);
            // Also keep original name in logs for readability
            copyOrMove(filePath, path.join(logsDir, file.replace('.md', '.log')), archiveDir);
        }

        // Remove the original file from the root reports folder
        try {
            fs.unlinkSync(filePath);
            console.log(`Reorganized file: ${file} -> reports/${matchedDomain}/`);
        } catch (err) {
            if (err.code === 'EBUSY') {
                console.warn(`Warning: File ${file} is busy/locked. Copied successfully, but could not delete original.`);
            } else {
                throw err;
            }
        }
    }

    console.log('Reorganization complete!');
}

runReorganization();
