"use strict";

// Pure JSON reducer. The host owns rendering, storage, cancellation and effects.
function reduce(input) {
    var state = input.state || {};
    var fields = input.fields || {};
    var event = input.event || { type: "init" };
    var draft = Object.prototype.hasOwnProperty.call(fields, "note") ? fields.note : (state.draft || "");
    var saved = state.saved || "";
    var message = "";

    if (event.type === "click" && event.eventId === "{{ID}}:save") {
        saved = draft;
        message = "Заметка сохранена.";
    }
    if (event.type === "click" && event.eventId === "{{ID}}:cancel") {
        draft = saved;
        message = "Изменения отменены.";
    }

    return {
        state: { draft: draft, saved: saved },
        view: { apiMajor: 1, apiMinor: 1, root: {
            kind: "column", id: "page", children: [
                { kind: "text", id: "heading", text: {{NAME}}, role: "page" },
                { kind: "input", id: "note", text: "Заметка", value: draft, event: "{{ID}}:draft" },
                { kind: "row", id: "actions", children: [
                    { kind: "button", id: "save", text: "Сохранить", style: "primary", event: "{{ID}}:save" },
                    { kind: "button", id: "cancel", text: "Отменить изменения", event: "{{ID}}:cancel" }
                ] },
                { kind: "text", id: "saved", text: saved ? "Сохранено: " + saved : "Сохранённых заметок пока нет.", role: "supporting" },
                { kind: "text", id: "message", text: message, role: "status" }
            ]
        } },
        requests: []
    };
}
