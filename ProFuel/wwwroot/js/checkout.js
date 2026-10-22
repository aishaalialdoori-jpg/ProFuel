(function () {
  'use strict';

  var form = document.getElementById('checkoutForm');
  if (!form) return;

  var vatRate = parseFloat(form.getAttribute('data-vat-rate')) || 0;
  var subtotal = parseFloat(form.getAttribute('data-subtotal')) || 0;
  var discount = parseFloat(form.getAttribute('data-discount')) || 0;
  var standard = parseFloat(form.getAttribute('data-standard')) || 0;

  var emirate = document.getElementById('Form_Emirate');
  var payBtn = document.getElementById('payBtn');
  var payBtnAmount = document.getElementById('payBtnAmount');
  var billingFields = document.getElementById('billingFields');

  function money(n) { return 'AED ' + n.toFixed(2); }
  function round2(n) { return Math.round((n + Number.EPSILON) * 100) / 100; }

  // Shipping, VAT and total change when the emirate changes.
  // (The server calculates the real numbers again when the order is created.)
  function recalc() {
    var option = emirate && emirate.selectedOptions ? emirate.selectedOptions[0] : null;
    var shipping = option && option.getAttribute('data-shipping')
      ? parseFloat(option.getAttribute('data-shipping')) : standard;

    var taxable = Math.max(0, subtotal - discount) + shipping;
    var vat = round2(taxable * vatRate);
    var total = round2(taxable + vat);

    document.getElementById('sumShipping').textContent = money(shipping);
    document.getElementById('sumVat').textContent = money(vat);
    document.getElementById('sumTotal').textContent = money(total);
    if (payBtnAmount) payBtnAmount.textContent = money(total);
  }
  if (emirate) emirate.addEventListener('change', recalc);
  recalc();

  // Billing address fields
  var billingRadios = form.querySelectorAll('input[name="Form.BillingOption"]');
  billingRadios.forEach(function (radio) {
    radio.addEventListener('change', function () {
      if (billingFields) billingFields.hidden = form.querySelector('input[name="Form.BillingOption"]:checked').value !== 'different';
    });
  });

  // Button text: "Pay now" for card, "Place order" for cash on delivery
  var payRadios = form.querySelectorAll('input[name="Form.PaymentMethod"]');
  function updateButtonLabel() {
    var checked = form.querySelector('input[name="Form.PaymentMethod"]:checked');
    if (!checked || !payBtn) return;
    var label = checked.value === 'Cod' ? form.getAttribute('data-label-cod') : form.getAttribute('data-label-pay');
    payBtn.firstChild.textContent = '\n                ' + label + '\n                · ';
  }
  payRadios.forEach(function (radio) { radio.addEventListener('change', updateButtonLabel); });

  // Stop double clicks creating two orders (only after the form passed validation)
  if (window.jQuery) {
    window.jQuery(form).on('submit', function () {
      var $form = window.jQuery(this);
      if ($form.valid && !$form.valid()) return;
      if (payBtn) payBtn.disabled = true;
    });
  }
})();