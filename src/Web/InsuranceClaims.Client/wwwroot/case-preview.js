export function createPdfUrl(bytes) {
    return URL.createObjectURL(new Blob([bytes], { type: 'application/pdf' }));
}

export function releasePdfUrl(url) {
    URL.revokeObjectURL(url);
}
