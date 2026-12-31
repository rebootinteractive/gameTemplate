using System;
using CorePublic.SaveSystem;
using UnityEngine;

namespace CorePublic.CurrencySystem
{
    [Serializable]
    public class Currency
    {
        public string name;
        public float defaultValue;
        public float Value => SaveStore.GetFloat(SaveKey, defaultValue);
        private string SaveKey => "currency_" + name;
        public Action<float> OnValueChanged { get; set; }
        public Action<float> OnNonRegisteredValueChanged { get; set; }
        public Action OnValueRegistered { get; set; }
        public Sprite icon;

        public float NonRegisteredValue { get; private set; }

        public bool Spend(float amount)
        {
            if (!CanSpend(amount))
            {
                return false;
            }

            var newValue = Value - amount;
            newValue = Mathf.Max(0, newValue);
            SaveStore.SetFloat(SaveKey, newValue);
            SaveStore.Save();
            OnValueChanged?.Invoke(newValue);
            return true;
        }

        public void Earn(float amount, bool register = true)
        {
            if (register)
            {
                var newValue = Value + amount;
                SaveStore.SetFloat(SaveKey, newValue);
                SaveStore.Save();
                OnValueChanged?.Invoke(newValue);
            }
            else
            {
                var newValue = NonRegisteredValue + amount;
                NonRegisteredValue = newValue;
                OnNonRegisteredValueChanged?.Invoke(newValue);
            }
        }
        
        public void RegisterNonRegisteredValue()
        {
            var newValue = Value + NonRegisteredValue;
            SaveStore.SetFloat(SaveKey, newValue);
            SaveStore.Save();
            OnValueChanged?.Invoke(newValue);
            NonRegisteredValue = 0;
            OnValueRegistered?.Invoke();
            OnNonRegisteredValueChanged?.Invoke(0);
        }

        public bool CanSpend(float amount)
        {
            return Value >= amount;
        }

        public void SetNonRegisteredValue(float value)
        {
            NonRegisteredValue = value;
            OnNonRegisteredValueChanged?.Invoke(value);
        }
        
        public void ClearNonRegisteredValue()
        {
            NonRegisteredValue = 0;
            OnNonRegisteredValueChanged?.Invoke(0);
        }

        public void ClearValue()
        {
            SaveStore.DeleteKey(SaveKey);
            OnValueChanged?.Invoke(Value);
        }   
    
    }
}