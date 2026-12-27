/* ==========================================================================
   UniConnect client-side interactions (vanilla JS, no framework)
   - Chip editors on Edit Profile
   - Live availability counter + bio counter + photo preview
   - Dynamic Browse search/filter (fetch partial + history.replaceState)
   - Create Group type switch + capacity stepper
   - Copy invite link
   ========================================================================== */
(function () {
    'use strict';

    function ready(fn) {
        if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', fn);
        } else {
            fn();
        }
    }

    /* ----------------------------------------------------------------------
       Chip editors (Interests, Skills offered/wanted, Subjects)
       ---------------------------------------------------------------------- */
    function initChipEditors() {
        var editors = document.querySelectorAll('[data-chip-editor]');

        // An option is unavailable when its tag is already chosen in this editor, or in
        // another editor of the same exclusive group (a skill is offered or wanted, not both).
        function syncOptions() {
            Array.prototype.forEach.call(editors, function (editor) {
                var group = editor.getAttribute('data-chip-exclusive');
                var taken = {};
                Array.prototype.forEach.call(editors, function (other) {
                    if (other === editor || (group && other.getAttribute('data-chip-exclusive') === group)) {
                        Array.prototype.forEach.call(other.querySelectorAll('[data-chip-id]'), function (chip) {
                            taken[chip.getAttribute('data-chip-id')] = true;
                        });
                    }
                });
                Array.prototype.forEach.call(editor.querySelectorAll('[data-chip-select] option'), function (option) {
                    option.disabled = option.value !== '' && taken[option.value] === true;
                });
            });
        }

        Array.prototype.forEach.call(editors, function (editor) {
            var field = editor.getAttribute('data-field');
            var select = editor.querySelector('[data-chip-select]');
            var addButton = editor.querySelector('[data-chip-add]');
            var list = editor.querySelector('[data-chip-list]');
            var inputs = editor.querySelector('[data-chip-inputs]');
            var empty = editor.querySelector('[data-chip-empty]');
            var count = editor.querySelector('[data-chip-count]');

            if (!field || !select || !list || !inputs) {
                return;
            }

            function chips() {
                return Array.prototype.slice.call(list.querySelectorAll('[data-chip-id]'));
            }

            function hasChip(id) {
                return chips().some(function (chip) {
                    return chip.getAttribute('data-chip-id') === id;
                });
            }

            function refresh() {
                var items = chips();
                if (empty) {
                    empty.classList.toggle('d-none', items.length > 0);
                }
                if (count) {
                    count.textContent = String(items.length);
                }
                syncOptions();
            }

            function addSelected() {
                var id = select.value;
                if (!id || hasChip(id)) {
                    select.value = '';
                    return;
                }

                var option = select.options[select.selectedIndex];
                var label = option ? option.textContent.trim() : id;

                var chip = document.createElement('span');
                chip.className = 'uc-chip uc-chip-removable';
                chip.setAttribute('data-chip-id', id);

                var text = document.createElement('span');
                text.textContent = label;

                var remove = document.createElement('button');
                remove.type = 'button';
                remove.className = 'uc-chip-remove';
                remove.setAttribute('data-chip-remove', '');
                remove.setAttribute('aria-label', 'Remove ' + label);
                remove.textContent = '×';

                chip.appendChild(text);
                chip.appendChild(remove);

                if (empty && empty.parentNode === list) {
                    list.insertBefore(chip, empty);
                } else {
                    list.appendChild(chip);
                }

                var hidden = document.createElement('input');
                hidden.type = 'hidden';
                hidden.name = field;
                hidden.value = id;
                hidden.setAttribute('data-chip-input', '');
                inputs.appendChild(hidden);

                select.value = '';
                refresh();
                select.focus();
            }

            function removeChip(chip) {
                var id = chip.getAttribute('data-chip-id');
                chip.remove();

                Array.prototype.forEach.call(inputs.querySelectorAll('[data-chip-input]'), function (input) {
                    if (input.value === id) {
                        input.remove();
                    }
                });

                refresh();
            }

            if (addButton) {
                addButton.addEventListener('click', addSelected);
            }

            // Choosing an option adds it straight away; the Add button still works for keyboard users.
            select.addEventListener('change', function () {
                if (select.value) {
                    addSelected();
                }
            });

            select.addEventListener('keydown', function (event) {
                if (event.key === 'Enter') {
                    event.preventDefault();
                    addSelected();
                }
            });

            list.addEventListener('click', function (event) {
                var button = event.target.closest('[data-chip-remove]');
                if (!button) {
                    return;
                }
                var chip = button.closest('[data-chip-id]');
                if (chip) {
                    removeChip(chip);
                }
            });

            refresh();
        });
    }

    /* ----------------------------------------------------------------------
       Bio character counter
       ---------------------------------------------------------------------- */
    function initBioCounter() {
        var input = document.querySelector('[data-bio-input]');
        var output = document.querySelector('[data-bio-count]');
        if (!input || !output) {
            return;
        }
        var update = function () {
            output.textContent = String(input.value.length);
        };
        input.addEventListener('input', update);
        update();
    }

    /* ----------------------------------------------------------------------
       Profile photo preview (falls back to initials)
       ---------------------------------------------------------------------- */
    function initPhotoPreview() {
        var input = document.querySelector('[data-photo-url]');
        var fallback = document.querySelector('[data-photo-fallback]');
        if (!input || !fallback) {
            return;
        }

        var initials = fallback.textContent.trim() || '?';
        fallback.setAttribute('data-initials', initials);
        var current = null;
        var requestId = 0;

        function reset() {
            fallback.textContent = initials;
            fallback.style.backgroundImage = '';
            fallback.style.backgroundSize = '';
            fallback.style.backgroundPosition = '';
        }

        function update() {
            var url = input.value.trim();
            if (url === current) {
                return;
            }
            current = url;
            var myRequest = ++requestId;

            if (!url || !/^https?:\/\//i.test(url)) {
                reset();
                return;
            }

            var probe = new Image();
            probe.onload = function () {
                if (myRequest !== requestId) {
                    return;
                }
                fallback.textContent = '';
                fallback.style.backgroundImage = 'url("' + url.replace(/["\\]/g, encodeURIComponent) + '")';
                fallback.style.backgroundSize = 'cover';
                fallback.style.backgroundPosition = 'center';
            };
            probe.onerror = function () {
                if (myRequest === requestId) {
                    reset();
                }
            };
            probe.src = url;
        }

        input.addEventListener('input', update);
        input.addEventListener('change', update);
    }

    /* ----------------------------------------------------------------------
       Availability counter
       ---------------------------------------------------------------------- */
    function initAvailability() {
        var checks = document.querySelectorAll('[data-avail-check]');
        var output = document.querySelector('[data-avail-count]');
        if (!checks.length || !output) {
            return;
        }

        function update(event) {
            if (event && event.target && event.target.checked) {
                var selected = document.querySelectorAll('[data-avail-check]:checked');
                if (selected.length > 21) {
                    event.target.checked = false;
                }
            }
            output.textContent = String(document.querySelectorAll('[data-avail-check]:checked').length);
        }

        Array.prototype.forEach.call(checks, function (check) {
            check.addEventListener('change', update);
        });
        update();
    }

    /* ----------------------------------------------------------------------
       Browse: tabs + left filter panel + dynamic results via /Browse/Results
       ---------------------------------------------------------------------- */
    function initBrowse() {
        var form = document.querySelector('[data-browse-form]');
        var results = document.querySelector('[data-browse-results]');
        if (!form || !results) {
            return;
        }

        var searchInput = document.querySelector('[data-browse-search]');
        var baseUrl = form.getAttribute('action') || '/Browse';
        baseUrl = baseUrl.split('?')[0];
        var resultsUrl = form.getAttribute('data-results-url') || '/Browse/Results';
        var debounceTimer = null;
        var controller = null;
        var spinner = null;

        function serialize() {
            var params = new URLSearchParams(new FormData(form));
            if (!params.get('q')) {
                params.delete('q');
            }
            if (!params.get('tab')) {
                params.set('tab', 'SportsGroups');
            }
            return params;
        }

        function setLoading(isLoading) {
            results.classList.toggle('is-loading', isLoading);
            results.setAttribute('aria-busy', isLoading ? 'true' : 'false');
            if (isLoading) {
                if (!spinner) {
                    spinner = document.createElement('div');
                    spinner.className = 'uc-browse-loading';
                    spinner.innerHTML = '<div class="spinner-border" role="status"><span class="visually-hidden">Loading results…</span></div>';
                    results.appendChild(spinner);
                }
            } else if (spinner) {
                spinner.remove();
                spinner = null;
            }
        }

        function removeError() {
            var existing = results.querySelector('.uc-browse-error');
            if (existing) {
                existing.remove();
            }
        }

        function showError() {
            if (results.querySelector('.uc-browse-error')) {
                return;
            }
            var box = document.createElement('div');
            box.className = 'alert alert-danger uc-browse-error';
            box.setAttribute('role', 'alert');
            box.textContent = 'We could not refresh the results. Check your connection and try again.';
            results.insertBefore(box, results.firstChild);
        }

        function updateLinks(params) {
            var base = baseUrl;
            var currentTab = params.get('tab') || 'SportsGroups';

            Array.prototype.forEach.call(document.querySelectorAll('.browse-tab'), function (link) {
                var tab = link.getAttribute('data-browse-tab');
                if (!tab) {
                    return;
                }
                var next = new URLSearchParams(params.toString());
                next.set('tab', tab);
                link.setAttribute('href', base + '?' + next.toString());
            });

            var reset = document.querySelector('[data-browse-reset-link]');
            if (reset) {
                reset.setAttribute('href', base + '?tab=' + encodeURIComponent(currentTab));
            }
        }

        function fetchResults() {
            var params = serialize();
            var query = params.toString();
            var requestUrl = resultsUrl + (query ? '?' + query : '');
            var pageUrl = baseUrl + (query ? '?' + query : '');

            updateLinks(params);

            if (controller) {
                controller.abort();
            }
            controller = new AbortController();
            removeError();
            setLoading(true);

            fetch(requestUrl, {
                method: 'GET',
                credentials: 'same-origin',
                headers: { 'X-Requested-With': 'XMLHttpRequest', 'Accept': 'text/html' },
                signal: controller.signal
            })
                .then(function (response) {
                    if (!response.ok) {
                        throw new Error('Request failed with status ' + response.status);
                    }
                    return response.text();
                })
                .then(function (html) {
                    results.innerHTML = html;
                    spinner = null;
                    setLoading(false);
                    window.history.replaceState({}, '', pageUrl);
                })
                .catch(function (error) {
                    if (error && error.name === 'AbortError') {
                        return;
                    }
                    setLoading(false);
                    showError();
                });
        }

        form.addEventListener('submit', function (event) {
            event.preventDefault();
            if (debounceTimer) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            fetchResults();
        });

        form.addEventListener('change', function (event) {
            // Ignore changes bubbling from the search box (it lives outside the form but joins via form="").
            if (searchInput && event.target === searchInput) {
                return;
            }
            fetchResults();
        });

        if (searchInput) {
            searchInput.addEventListener('input', function () {
                if (debounceTimer) {
                    window.clearTimeout(debounceTimer);
                }
                debounceTimer = window.setTimeout(function () {
                    debounceTimer = null;
                    fetchResults();
                }, 280);
            });
        }

        // Remember the initial query so a redundant fetch is not fired on load.
        var initialParams = serialize();
        updateLinks(initialParams);
    }

    /* ----------------------------------------------------------------------
       Create Group: sports/study toggle + capacity stepper
       ---------------------------------------------------------------------- */
    function initCreateGroup() {
        var radios = document.querySelectorAll('[data-group-type]');
        var sections = document.querySelectorAll('[data-group-section]');
        if (radios.length && sections.length) {
            var syncSections = function () {
                var checked = document.querySelector('[data-group-type]:checked');
                var value = checked ? checked.value : 'Sports';
                Array.prototype.forEach.call(sections, function (section) {
                    var show = section.getAttribute('data-group-section') === value;
                    section.classList.toggle('d-none', !show);
                });
            };
            Array.prototype.forEach.call(radios, function (radio) {
                radio.addEventListener('change', syncSections);
            });
            syncSections();
        }

        var capacityInput = document.querySelector('[data-capacity-input]');
        if (capacityInput) {
            var minCap = parseInt(capacityInput.getAttribute('min') || '2', 10);
            var maxCap = parseInt(capacityInput.getAttribute('max') || '30', 10);
            if (isNaN(minCap)) { minCap = 2; }
            if (isNaN(maxCap)) { maxCap = 30; }

            var clamp = function (value) {
                var parsed = parseInt(value, 10);
                if (isNaN(parsed)) {
                    parsed = Math.max(minCap, 11);
                }
                return Math.min(maxCap, Math.max(minCap, parsed));
            };

            Array.prototype.forEach.call(document.querySelectorAll('[data-capacity-step]'), function (button) {
                button.addEventListener('click', function () {
                    var step = parseInt(button.getAttribute('data-capacity-step'), 10) || 0;
                    capacityInput.value = String(clamp(parseInt(capacityInput.value, 10) + step));
                    capacityInput.dispatchEvent(new Event('input', { bubbles: true }));
                });
            });

            capacityInput.addEventListener('change', function () {
                if (capacityInput.value !== '') {
                    var clamped = String(clamp(capacityInput.value));
                    if (capacityInput.value !== clamped) {
                        capacityInput.value = clamped;
                    }
                }
            });
        }
    }

    /* ----------------------------------------------------------------------
       Copy invite / share link
       ---------------------------------------------------------------------- */
    function initCopyButtons() {
        Array.prototype.forEach.call(document.querySelectorAll('[data-copy-url]'), function (button) {
            button.addEventListener('click', function () {
                var text = button.getAttribute('data-copy-url') || '';
                var container = button.closest('section, .uc-card') || document;
                var feedback = container.querySelector('[data-copy-feedback]');
                var source = container.querySelector('[data-copy-source]');

                function done(ok) {
                    if (!feedback) {
                        return;
                    }
                    feedback.textContent = ok ? 'Link copied to clipboard.' : 'Could not copy automatically — select the link and copy it.';
                    feedback.classList.toggle('text-success', ok);
                    feedback.classList.toggle('text-danger', !ok);
                    feedback.classList.remove('d-none');
                    window.setTimeout(function () {
                        feedback.classList.add('d-none');
                    }, 2400);
                }

                function fallbackCopy() {
                    try {
                        if (source) {
                            source.focus();
                            source.select();
                            source.setSelectionRange(0, text.length);
                        }
                        var ok = document.execCommand('copy');
                        done(ok);
                        if (!ok) {
                            throw new Error('copy failed');
                        }
                    } catch (e) {
                        if (source) {
                            source.focus();
                            source.select();
                        }
                        done(false);
                    }
                }

                if (navigator.clipboard && window.isSecureContext) {
                    navigator.clipboard.writeText(text).then(function () {
                        done(true);
                    }).catch(fallbackCopy);
                } else {
                    fallbackCopy();
                }
            });
        });
    }

    /* ----------------------------------------------------------------------
       Custom role requirements builder (Create Group + Group Details modal)
       ---------------------------------------------------------------------- */
    function initRoleBuilders() {
        var builders = document.querySelectorAll('[data-role-builder]');
        Array.prototype.forEach.call(builders, function (builder) {
            var rowsContainer = builder.querySelector('[data-role-rows]');
            var addButton = builder.querySelector('[data-role-add]');
            var totalBadge = builder.querySelector('[data-role-total]');
            var warning = builder.querySelector('[data-role-warning]');
            var capacitySelector = builder.getAttribute('data-capacity-input-selector');
            var capacityInput = capacitySelector ? document.querySelector(capacitySelector) : null;
            var fixedMax = parseInt(builder.getAttribute('data-max-capacity') || '0', 10);
            var form = builder.closest('form');
            var submitBtn = form ? form.querySelector('button[type="submit"]') : null;
            var fieldNames = builder.closest('#editRolesModal')
                ? { name: 'roleNames', count: 'roleCounts', list: 'edit-sports-role-suggestions' }
                : { name: 'RoleNames', count: 'RoleCounts', list: 'sports-role-suggestions' };

            if (!rowsContainer) {
                return;
            }

            function maxCapacity() {
                if (capacityInput) {
                    var parsed = parseInt(capacityInput.value, 10);
                    return isNaN(parsed) ? 11 : parsed;
                }
                return fixedMax || 30;
            }

            function updateSummary() {
                var total = 0;
                var countInputs = rowsContainer.querySelectorAll('[data-role-count]');
                Array.prototype.forEach.call(countInputs, function (inp) {
                    var val = parseInt(inp.value, 10);
                    if (!isNaN(val) && val > 0) {
                        total += val;
                    }
                });

                var max = maxCapacity();
                var over = total > max;

                if (totalBadge) {
                    totalBadge.textContent = total + ' / ' + max + ' assigned';
                    totalBadge.classList.toggle('text-bg-danger', over);
                    totalBadge.classList.toggle('uc-badge-soft-primary', !over);
                }

                if (warning) {
                    if (over) {
                        warning.textContent = 'Total (' + total + ') exceeds max capacity (' + max + '). Reduce a count or increase capacity.';
                        warning.classList.remove('d-none');
                    } else {
                        warning.textContent = '';
                        warning.classList.add('d-none');
                    }
                }

                if (submitBtn && builder.closest('#editRolesModal')) {
                    submitBtn.disabled = over;
                }
            }

            function addRow(roleName, roleCount) {
                var row = document.createElement('div');
                row.className = 'uc-role-row';
                row.setAttribute('data-role-row', '');

                var nameInput = document.createElement('input');
                nameInput.type = 'text';
                nameInput.className = 'form-control form-control-sm';
                nameInput.name = fieldNames.name;
                nameInput.maxLength = 40;
                nameInput.setAttribute('list', fieldNames.list);
                nameInput.placeholder = 'Role name (e.g. Bowler)';
                nameInput.value = roleName || '';

                var group = document.createElement('div');
                group.className = 'input-group input-group-sm uc-role-count-group';

                var label = document.createElement('span');
                label.className = 'input-group-text';
                label.textContent = 'Qty';

                var countInput = document.createElement('input');
                countInput.type = 'number';
                countInput.className = 'form-control text-center';
                countInput.name = fieldNames.count;
                countInput.min = '1';
                countInput.max = '30';
                countInput.step = '1';
                countInput.value = String(roleCount || 1);
                countInput.setAttribute('aria-label', 'Required player count');
                countInput.setAttribute('data-role-count', '');

                group.appendChild(label);
                group.appendChild(countInput);

                var removeBtn = document.createElement('button');
                removeBtn.type = 'button';
                removeBtn.className = 'btn btn-sm btn-outline-secondary uc-role-remove';
                removeBtn.setAttribute('data-role-remove', '');
                removeBtn.setAttribute('aria-label', 'Remove role');
                removeBtn.textContent = '×';

                row.appendChild(nameInput);
                row.appendChild(group);
                row.appendChild(removeBtn);
                rowsContainer.appendChild(row);
                updateSummary();
                return nameInput;
            }

            if (addButton) {
                addButton.addEventListener('click', function () {
                    var input = addRow('', 1);
                    input.focus();
                });
            }

            Array.prototype.forEach.call(builder.querySelectorAll('[data-role-quick]'), function (btn) {
                btn.addEventListener('click', function () {
                    var preset = btn.getAttribute('data-role-quick') || '';
                    if (!preset) {
                        return;
                    }
                    var existingInputs = rowsContainer.querySelectorAll('input[type="text"]');
                    var found = null;
                    Array.prototype.forEach.call(existingInputs, function (inp) {
                        if (inp.value.trim().toLowerCase() === preset.toLowerCase()) {
                            found = inp;
                        }
                    });
                    if (found) {
                        var row = found.closest('[data-role-row]');
                        var qty = row ? row.querySelector('[data-role-count]') : null;
                        if (qty) {
                            qty.value = String(Math.min(30, (parseInt(qty.value, 10) || 0) + 1));
                            updateSummary();
                        }
                    } else {
                        addRow(preset, 1);
                    }
                });
            });

            rowsContainer.addEventListener('click', function (event) {
                var btn = event.target.closest('[data-role-remove]');
                if (!btn) {
                    return;
                }
                var row = btn.closest('[data-role-row]');
                if (row) {
                    row.remove();
                    updateSummary();
                }
            });

            rowsContainer.addEventListener('input', updateSummary);
            rowsContainer.addEventListener('change', updateSummary);

            if (capacityInput) {
                capacityInput.addEventListener('input', updateSummary);
                capacityInput.addEventListener('change', updateSummary);
            }

            updateSummary();
        });
    }

    /* ----------------------------------------------------------------------
       Schedule picker (Specific date or Weekly days + Start/End time)
       Builds a readable string containing the day name & Morning/Afternoon/Evening
       so MatchingService and Browse schedule filters keep working automatically.
       ---------------------------------------------------------------------- */
    function initSchedulePickers() {
        var pickers = document.querySelectorAll('[data-schedule-picker]');
        var dayNames = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
        var monthNames = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

        function formatTime12(hhmm) {
            if (!hhmm || hhmm.indexOf(':') < 0) {
                return '';
            }
            var parts = hhmm.split(':');
            var h = parseInt(parts[0], 10);
            var m = parseInt(parts[1], 10);
            if (isNaN(h) || isNaN(m)) {
                return '';
            }
            var ampm = h >= 12 ? 'PM' : 'AM';
            var h12 = h % 12;
            if (h12 === 0) {
                h12 = 12;
            }
            return h12 + ':' + String(m).padStart(2, '0') + ' ' + ampm;
        }

        function timeSlotLabel(hhmm) {
            if (!hhmm || hhmm.indexOf(':') < 0) {
                return '';
            }
            var h = parseInt(hhmm.split(':')[0], 10);
            if (isNaN(h)) {
                return '';
            }
            if (h < 12) {
                return 'Morning';
            }
            if (h < 17) {
                return 'Afternoon';
            }
            return 'Evening';
        }

        function parse12To24(text) {
            var match = text.match(/(\d{1,2}):(\d{2})\s*(AM|PM)/i);
            if (!match) {
                return null;
            }
            var h = parseInt(match[1], 10);
            var m = parseInt(match[2], 10);
            var ampm = match[3].toUpperCase();
            if (ampm === 'PM' && h < 12) {
                h += 12;
            } else if (ampm === 'AM' && h === 12) {
                h = 0;
            }
            return String(h).padStart(2, '0') + ':' + String(m).padStart(2, '0');
        }

        function joinDays(list) {
            if (list.length === 0) {
                return '';
            }
            if (list.length === 1) {
                return list[0];
            }
            if (list.length === 2) {
                return list[0] + ' & ' + list[1];
            }
            return list.slice(0, -1).join(', ') + ' & ' + list[list.length - 1];
        }

        Array.prototype.forEach.call(pickers, function (picker) {
            var modeRadios = picker.querySelectorAll('[data-schedule-mode]');
            var datePanel = picker.querySelector('[data-schedule-panel="date"]');
            var weeklyPanel = picker.querySelector('[data-schedule-panel="weekly"]');
            var dateInput = picker.querySelector('[data-schedule-date]');
            var dayChecks = picker.querySelectorAll('[data-schedule-day]');
            var startInput = picker.querySelector('[data-schedule-start]');
            var endInput = picker.querySelector('[data-schedule-end]');
            var output = picker.querySelector('[data-schedule-output]');

            if (!output) {
                return;
            }

            function currentMode() {
                var checked = picker.querySelector('[data-schedule-mode]:checked');
                return checked ? checked.value : 'date';
            }

            function setMode(mode) {
                Array.prototype.forEach.call(modeRadios, function (r) {
                    r.checked = r.value === mode;
                });
                if (datePanel) {
                    datePanel.classList.toggle('d-none', mode !== 'date');
                }
                if (weeklyPanel) {
                    weeklyPanel.classList.toggle('d-none', mode !== 'weekly');
                }
            }

            function rebuild() {
                var mode = currentMode();
                var startVal = startInput ? startInput.value : '';
                var endVal = endInput ? endInput.value : '';
                var startText = formatTime12(startVal);
                var endText = formatTime12(endVal);
                var slot = timeSlotLabel(startVal);
                var timePart = '';

                if (startText && endText) {
                    timePart = startText + ' – ' + endText;
                } else if (startText) {
                    timePart = startText;
                }

                if (slot) {
                    timePart = timePart ? timePart + ' (' + slot + ')' : slot;
                }

                if (mode === 'date') {
                    if (!dateInput || !dateInput.value) {
                        return;
                    }
                    var parts = dateInput.value.split('-');
                    if (parts.length !== 3) {
                        return;
                    }
                    var dt = new Date(parseInt(parts[0], 10), parseInt(parts[1], 10) - 1, parseInt(parts[2], 10));
                    if (isNaN(dt.getTime())) {
                        return;
                    }
                    var dayLabel = dayNames[dt.getDay()];
                    var dateLabel = dt.getDate() + ' ' + monthNames[dt.getMonth()] + ' ' + dt.getFullYear();
                    output.value = dayLabel + ', ' + dateLabel + (timePart ? ' · ' + timePart : '');
                } else {
                    var selectedDays = [];
                    Array.prototype.forEach.call(dayChecks, function (chk) {
                        if (chk.checked) {
                            selectedDays.push(chk.value);
                        }
                    });
                    if (selectedDays.length === 0) {
                        return;
                    }
                    output.value = joinDays(selectedDays) + (timePart ? ' · ' + timePart : '');
                }
            }

            // Pre-populate controls when editing an existing schedule string.
            var existing = (output.value || '').trim();
            if (existing) {
                var dateMatch = existing.match(/(\d{1,2})\s+(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\s+(\d{4})/i);
                var timeMatches = existing.match(/\d{1,2}:\d{2}\s*(?:AM|PM)/gi);

                if (timeMatches && timeMatches.length >= 1 && startInput) {
                    var parsedStart = parse12To24(timeMatches[0]);
                    if (parsedStart) {
                        startInput.value = parsedStart;
                    }
                }
                if (timeMatches && timeMatches.length >= 2 && endInput) {
                    var parsedEnd = parse12To24(timeMatches[1]);
                    if (parsedEnd) {
                        endInput.value = parsedEnd;
                    }
                }

                if (dateMatch && dateInput) {
                    var d = String(parseInt(dateMatch[1], 10)).padStart(2, '0');
                    var mIdx = monthNames.findIndex(function (mn) {
                        return mn.toLowerCase() === dateMatch[2].toLowerCase();
                    });
                    if (mIdx >= 0) {
                        dateInput.value = dateMatch[3] + '-' + String(mIdx + 1).padStart(2, '0') + '-' + d;
                    }
                    setMode('date');
                } else {
                    var foundDay = false;
                    Array.prototype.forEach.call(dayChecks, function (chk) {
                        if (existing.toLowerCase().indexOf(chk.value.toLowerCase()) >= 0) {
                            chk.checked = true;
                            foundDay = true;
                        }
                    });
                    if (foundDay) {
                        setMode('weekly');
                    }
                }
            }

            Array.prototype.forEach.call(modeRadios, function (radio) {
                radio.addEventListener('change', function () {
                    setMode(radio.value);
                    rebuild();
                });
            });

            if (dateInput) {
                dateInput.addEventListener('change', rebuild);
                dateInput.addEventListener('input', rebuild);
            }
            Array.prototype.forEach.call(dayChecks, function (chk) {
                chk.addEventListener('change', rebuild);
            });
            if (startInput) {
                startInput.addEventListener('change', rebuild);
                startInput.addEventListener('input', rebuild);
            }
            if (endInput) {
                endInput.addEventListener('change', rebuild);
                endInput.addEventListener('input', rebuild);
            }
        });
    }

    ready(function () {
        initChipEditors();
        initBioCounter();
        initPhotoPreview();
        initAvailability();
        initBrowse();
        initCreateGroup();
        initRoleBuilders();
        initSchedulePickers();
        initCopyButtons();
    });
})();
