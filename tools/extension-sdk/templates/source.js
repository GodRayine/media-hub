"use strict";

// An OPTIONAL Internet Archive adapter, installed only by the user's choice.
// Media Hub itself has no required site/provider. Saved URLs need no adapter.
function request(input) {
    if (input.operation === "search") {
        var page = input.cursor ? Number(input.cursor) : 1;
        if (!Number.isInteger(page) || page < 1 || page > 10000) throw new Error("Invalid cursor");
        var query = "mediatype:movies AND title:(" + input.text.replace(/[():]/g, " ") + ")";
        return { url: "https://archive.org/advancedsearch.php?q=" + encodeURIComponent(query) +
            "&output=json&fl[]=identifier&fl[]=title&fl[]=description&rows=" + input.limit + "&page=" + page };
    }
    return { url: "https://archive.org/metadata/" + encodeURIComponent(input.release.externalId) };
}

function plain(value) {
    return String(Array.isArray(value) ? value.join(" ") : (value || ""))
        .replace(/<[^>]*>/g, " ").replace(/\s+/g, " ").trim().slice(0, 4000);
}

function parse(input) {
    if (input.response.status !== 200) throw new Error("Archive is temporarily unavailable");
    var data = JSON.parse(input.response.body);
    if (input.request.operation === "search") {
        var page = input.request.cursor ? Number(input.request.cursor) : 1;
        var items = (data.response.docs || []).slice(0, input.request.limit).map(function (item) {
            return { id: String(item.identifier), title: plain(item.title).slice(0, 512) || String(item.identifier), description: plain(item.description) };
        });
        return { items: items, cursor: items.length === input.request.limit ? String(page + 1) : null };
    }
    var metadata = data.metadata || {};
    var identifier = input.request.release.externalId;
    var links = (data.files || []).filter(function (file) {
        return /\.(mp4|mkv|webm|mov|ogg|ogv|torrent)$/i.test(file.name || "");
    }).slice(0, 50).map(function (file, index) {
        return { id: String(index), label: plain(file.name).slice(0, 512),
            address: "https://archive.org/download/" + encodeURIComponent(identifier) + "/" + encodeURIComponent(file.name) };
    });
    return { title: plain(metadata.title).slice(0, 512) || identifier, description: plain(metadata.description),
        options: [], links: links };
}
