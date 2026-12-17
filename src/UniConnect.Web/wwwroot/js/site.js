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

                if (option) {
                    option.disabled = true;
                }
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

                Array.prototype.forEach.call(select.options, function (option) {
                    if (option.value === id) {
                        option.disabled = false;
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
            var clamp = function (value) {
                var parsed = parseInt(value, 10);
                if (isNaN(parsed)) {
                    parsed = 11;
                }
                return Math.min(30, Math.max(2, parsed));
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

    ready(function () {
        initChipEditors();
        initBioCounter();
        initPhotoPreview();
        initAvailability();
        initBrowse();
        initCreateGroup();
        initCopyButtons();
    });
})();
