(function () {
  'use strict';

  var form = document.getElementById('payment-form');
  if (!form || typeof Stripe === 'undefined') return;

  var stripe = Stripe(form.getAttribute('data-publishable-key'));
  var isArabic = document.documentElement.lang === 'ar';
  var elements = stripe.elements({ locale: isArabic ? 'ar' : 'en' });

  // Card fields in your colors and font
  var style = {
    base: {
      color: '#111111',
      fontFamily: 'Inter, Cairo, system-ui, sans-serif',
      fontSize: '16px',
      '::placeholder': { color: '#9CA3AF' }
    },
    invalid: { color: '#B91C1C' }
  };

  var cardNumber = elements.create('cardNumber', { style: style, showIcon: true });
  var cardExpiry = elements.create('cardExpiry', { style: style });
  var cardCvc = elements.create('cardCvc', { style: style });

  cardNumber.mount('#card-number');
  cardExpiry.mount('#card-expiry');
  cardCvc.mount('#card-cvc');

  var button = document.getElementById('payBtn');
  var message = document.getElementById('payment-message');
  var nameInput = document.getElementById('card-name');

  // Show Stripe's error messages (wrong number, expired card...) under the fields
  [cardNumber, cardExpiry, cardCvc].forEach(function (field) {
    field.on('change', function (event) {
      message.textContent = event.error ? event.error.message : '';
    });
  });

  form.addEventListener('submit', function (event) {
    event.preventDefault();
    button.disabled = true;
    message.textContent = '';

    stripe.confirmCardPayment(form.getAttribute('data-client-secret'), {
      payment_method: {
        card: cardNumber,
        billing_details: { name: nameInput ? nameInput.value : '' }
      }
    }).then(function (result) {
      if (result.error) {
        message.textContent = result.error.message || '';
        button.disabled = false;
        return;
      }

      // Paid at Stripe. Go to the result page, which waits until the order is marked Paid
      var url = form.getAttribute('data-return-url');
      window.location.href = url + (url.indexOf('?') > -1 ? '&' : '?') + 'redirect_status=succeeded';
    });
  });
})();