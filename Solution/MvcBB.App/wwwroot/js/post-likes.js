// Like/unlike on the discussion page (Threads/Details): sends the like form
// in the background and updates the button and the thread's like total in
// place. Without JavaScript (or fetch) the form posts normally and the page
// reloads at the post.
(function () {
    if (!window.fetch || !window.FormData) {
        return;
    }

    function render(form, liked, count) {
        var button = form.querySelector('button[type="submit"]');
        var icon = document.createElement('i');
        icon.className = 'bi bi-hand-thumbs-up' + (liked ? '-fill' : '');
        button.textContent = '';
        button.appendChild(icon);
        button.appendChild(document.createTextNode(' ' + (count > 0 ? count : 'Like')));
    }

    // The total covers every page of the discussion, so it's adjusted by this
    // one like rather than added up from the posts on screen.
    function adjustThreadTotal(change) {
        var total = document.getElementById('threadLikeTotal');
        if (!total) {
            return;
        }
        var count = Math.max(0, parseInt(total.getAttribute('data-count'), 10) + change);
        total.setAttribute('data-count', count);
        total.textContent = count + (count === 1 ? ' Like' : ' Likes');
    }

    function clearError(post) {
        var old = post.querySelector('.like-error');
        if (old) {
            old.remove();
        }
    }

    function showError(post, message) {
        clearError(post);
        var alert = document.createElement('div');
        alert.className = 'like-error alert alert-danger py-2 px-3 small rounded-0 mb-0';
        alert.setAttribute('role', 'alert');
        alert.textContent = message;
        post.insertBefore(alert, post.querySelector(':scope > .card-body'));
    }

    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!form.classList || !form.classList.contains('like-form')) {
            return;
        }
        event.preventDefault();

        // A like is a toggle, so a second click while the first is still on
        // its way would undo it.
        if (form.getAttribute('data-pending') === 'true') {
            return;
        }
        form.setAttribute('data-pending', 'true');

        var post = form.closest('.thread-post');
        var wasLiked = !!form.querySelector('.bi-hand-thumbs-up-fill');
        clearError(post);

        // A failed request is never re-sent as a normal form post: the like may
        // already have been saved, and sending it again would reverse it.
        fetch(form.getAttribute('action'), {
            method: 'POST',
            body: new FormData(form), // includes the antiforgery token
            credentials: 'same-origin',
            headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' }
        })
            .then(function (response) {
                if (response.status === 401) {
                    // Signed out, or the session has expired.
                    window.location.href = form.getAttribute('data-login-url');
                    return;
                }
                if (response.redirected) {
                    // The site wants the member elsewhere first (such as a
                    // required password change) - reloading takes them there.
                    window.location.reload();
                    return;
                }
                return response.json()
                    .catch(function () { return null; })
                    .then(function (data) {
                        if (response.ok && data && typeof data.liked === 'boolean') {
                            render(form, data.liked, data.likeCount);
                            if (data.liked !== wasLiked) {
                                adjustThreadTotal(data.liked ? 1 : -1);
                            }
                        } else if (response.status === 400) {
                            // The antiforgery check: the token on this page no
                            // longer matches who is signed in.
                            showError(post, 'This page is out of date. Reload it and try again.');
                        } else {
                            showError(post, (data && data.message) || "Your like couldn't be saved. Please try again.");
                        }
                    });
            })
            .catch(function () {
                showError(post, "Couldn't reach the server. Reload the page to check whether your like was saved.");
            })
            .then(function () {
                form.removeAttribute('data-pending');
            });
    });
})();
