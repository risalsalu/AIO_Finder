function validatePhone(phoneStr) {
    if (!phoneStr || phoneStr.trim() === '' || phoneStr === 'Not Available') {
        return { isValid: false, formattedPhone: 'Not Available', type: 'Missing' };
    }
    
    const clean = phoneStr.replace(/[^\d+]/g, '');
    
    // Mobile test
    if (/^(\+?91)?[6789]\d{9}$/.test(clean)) {
        let num = clean.replace(/^\+?91/, '');
        return { isValid: true, formattedPhone: `+91 ${num.slice(0, 5)} ${num.slice(5)}`, type: 'Mobile' };
    }
    
    // Landline test
    if (/^(\+?91)?(0?484|0?\d{3,4})\d{6,8}$/.test(clean)) {
        let num = clean.replace(/^\+?91/, '');
        if (!num.startsWith('0') && num.length <= 10) num = '0' + num;
        return { isValid: true, formattedPhone: `+91 ${num}`, type: 'Landline' };
    }

    if (/^\+?\d{10,14}$/.test(clean)) {
        return { isValid: true, formattedPhone: clean.startsWith('+') ? clean : `+${clean}`, type: 'Standard' };
    }

    return { isValid: false, formattedPhone: phoneStr, type: 'Invalid Format' };
}

function validateAddress(addrObj) {
    const { area, city, district, state, postalCode } = addrObj;
    const hasArea = !!area;
    const hasCity = !!city;
    const hasDistrict = !!district;
    const hasState = !!state;
    const hasPincode = !!postalCode && /^\d{6}$/.test(postalCode);

    if (hasArea && hasCity && hasState && hasPincode) {
        return { isValid: true, status: 'Valid - Complete', score: 100 };
    } else if (hasArea && (hasCity || hasDistrict) && hasState) {
        return { isValid: true, status: 'Valid - Partial (Missing Postal Code)', score: 80 };
    } else if (hasArea && (hasCity || hasState)) {
        return { isValid: true, status: 'Valid - Basic', score: 60 };
    } else {
        return { isValid: false, status: 'Incomplete Address', score: 40 };
    }
}

module.exports = {
    validatePhone,
    validateAddress
};
