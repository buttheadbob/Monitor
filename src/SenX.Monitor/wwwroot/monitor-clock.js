// The browser's time zone, so the page writes times in the same zone its charts draw them in.
export function zone() {
    const name = Intl.DateTimeFormat().resolvedOptions().timeZone || "";
    return { name, offset: -new Date().getTimezoneOffset() };
}
