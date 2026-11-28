const characters = [
    null, // LUPP is already shown in the HTML.
    {
        image: 'gummianden/reactions/pair-debugging.webp',
        message: 'Hej, det er Gummianden! Lad os fejlfinde. Kan du åbne en anden hjemmeside? Hvis den heller ikke virker, så tjek Wi-Fi eller mobildata.'
    },
    {
        image: 'whale/reactions/help.webp',
        message: 'Hej, det er hvalen Docker! Er du på skolens Wi-Fi? Tjek, om netværket beder dig logge ind, og prøv så LUP igen.'
    },
    {
        image: 'beaver/reactions/help.webp',
        message: 'Hej, det er Bæver! Lad os teste én ting ad gangen. Har du mobildata, så prøv at skifte fra Wi-Fi og se, om LUP kommer tilbage.'
    }
];

const character = characters[Math.floor(Math.random() * characters.length)];
if (character) {
    document.getElementById('offline-character').src = '/images/characters/' + character.image;
    document.getElementById('offline-message').textContent = character.message;
}

document.querySelector('.retry').addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    if (location.pathname === '/offline/index.html') return;

    event.preventDefault();
    location.reload();
});
