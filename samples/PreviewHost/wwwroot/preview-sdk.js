// Stands in for Quasar's browser SDK: the one call Monitor's pages make, answered by the preview itself.
window.quasarSdk = {
    async request(plugin, operation, payload) {
        const response = await fetch("preview/operations/" + plugin + "/" + operation, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload),
        });

        if (!response.ok)
            throw new Error(await response.text());

        return response.json();
    },
};
