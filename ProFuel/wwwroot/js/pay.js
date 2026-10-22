(function () {
  'use strict';

  var form = document.getElementById('payment-form');
  if (!form || typeof Stripe === 'undefined') return;

  var stripe = Stripe(form.getAttribute('data-publishable-key'));
  var isArabic = document.documentElement.lang === 'ar';

  // The card fields use your colors and fonts
  var elements = stripe.elements({
    clientSecret: form.getAttribute('data-client-secret'),
    locale: isArabic ? 'ar' : 'en',
    appearance: {
      theme: 'stripe',
      variables: {
        colorPrimary: '#FF5A1F',
        colorBackground: '#FFFFFF',
        colorText: '#111111',
        colorDanger: '#B91C1C',
        fontFamily: 'Inter, Cairo, system-ui, sans-serif',
        borderRadius: '10px',
        spacingUnit: '4px'
      }
    }
  });

  var paymentElement = elements.create('payment', { layout: 'tabs' });
  paymentElement.mount('#payment-element');

  var button = document.getElementById('payBtn');
  var message = document.getElementById('payment-message');

  form.addEventListener('submit', function (event) {
    event.preventDefault();
    button.disabled = true;
    message.textContent = '';

    stripe.confirmPayment({
      elements: elements,
      confirmParams: { return_url: form.getAttribute('data-return-url') }
    }).then(function (result) {
      // If everything works, Stripe sends the customer to the return address, so we only get here on errors
      if (result.error) {
        message.textContent = result.error.message || '';
        button.disabled = false;
      }
    });
  });
})();