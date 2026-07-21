const fs = require('fs');
const path = require('path');

class DomainLogger {
    constructor(domainLogsDir) {
        this.domainLogsDir = domainLogsDir;
        if (domainLogsDir && !fs.existsSync(domainLogsDir)) {
            fs.mkdirSync(domainLogsDir, { recursive: true });
        }
    }

    log(type, msg) {
        const time = new Date().toISOString();
        const formatted = `[${time}] [${type.toUpperCase()}] ${msg}\n`;
        console.log(`[${type.toUpperCase()}] ${msg}`);
        
        if (this.domainLogsDir) {
            const filePath = path.join(this.domainLogsDir, `${type.toLowerCase()}.log`);
            fs.appendFileSync(filePath, formatted, 'utf8');
        }
    }

    info(msg) { this.log('info', msg); }
    error(msg) { this.log('error', msg); }
    api(msg) { this.log('api', msg); }
    duplicate(msg) { this.log('duplicate', msg); }
    validation(msg) { this.log('validation', msg); }
}

module.exports = {
    DomainLogger,
    systemLogger: new DomainLogger(null)
};
