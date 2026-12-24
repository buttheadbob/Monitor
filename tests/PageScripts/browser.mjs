// A small stand-in for a browser's page: only what Monitor's own scripts use of one.
import { readFileSync } from "node:fs";

// The scripts write times as the reader's computer has them, and the tests expect UTC.
process.env.TZ = "UTC";

export class Element {
    constructor(tag, attributes = {}, children = []) {
        this.tag = tag;
        this.attributes = attributes;
        this.children = [];
        this.parentElement = null;
        this.style = {};
        this.dataset = {};
        this.listeners = {};
        this.hidden = false;
        this.open = false;
        this.className = attributes.class ?? "";
        this.innerHTML = "";
        this.textContent = "";
        this.clientWidth = 400;
        this.isConnected = true;
        this.classList = { toggle() {} };
        children.forEach(child => this.appendChild(child));
    }

    appendChild(child) {
        child.parentElement = this;
        this.children.push(child);
        return child;
    }

    after(next) {
        next.parentElement = this.parentElement;
        this.parentElement.children.push(next);
    }

    remove() {
        if (this.parentElement) this.parentElement.children = this.parentElement.children.filter(child => child !== this);
        this.parentElement = null;
    }

    addEventListener(name, run) {
        this.listeners[name] = run;
    }

    removeEventListener(name) {
        delete this.listeners[name];
    }

    contains(other) {
        for (let at = other; at; at = at.parentElement) if (at === this) return true;
        return false;
    }

    // Takes .class, [attribute], [attribute="value"] and tag[attribute], which is all the scripts ask for.
    matches(selector) {
        if (selector.startsWith(".")) return this.className === selector.slice(1);
        const [, tag, name, value] = /^(\w*)\[([\w-]+)(?:="(.*)")?\]$/.exec(selector);
        return (tag === "" || tag === this.tag) && name in this.attributes && (value === undefined || this.attributes[name] === value);
    }

    querySelectorAll(selector) {
        return this.children.flatMap(child => [...(child.matches(selector) ? [child] : []), ...child.querySelectorAll(selector)]);
    }

    querySelector(selector) {
        return this.querySelectorAll(selector)[0] ?? null;
    }

    closest(selector) {
        for (let at = this; at; at = at.parentElement) if (at.matches(selector)) return at;
        return null;
    }
}

globalThis.document = new Element("document");
document.head = new Element("head");
document.createElement = tag => new Element(tag);
globalThis.window = globalThis;

/** One of the scripts in wwwroot. Read as data, so Node takes it for a module whatever folder it's in. */
export const load = name => {
    const source = readFileSync(new URL("../../src/SenX.Monitor/wwwroot/" + name, import.meta.url));
    return import("data:text/javascript;base64," + source.toString("base64"));
};

/** Waits until something is so, for five seconds at most. */
export const until = async so => {
    for (let tries = 0; tries < 1000 && !so(); tries++) await new Promise(go => setTimeout(go, 5));
};
