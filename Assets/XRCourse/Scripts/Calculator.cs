using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace XRCourse
{
    /// <summary>
    /// Exercise 3: simple four-function calculator driven by world-space UI buttons.
    /// Keep this component on an object that stays active; <see cref="panel"/> is what gets shown/hidden.
    /// </summary>
    public class Calculator : MonoBehaviour
    {
        [Tooltip("Text element that shows the current entry / result.")]
        public Text display;

        [Tooltip("Visual root that is shown/hidden by Toggle() (e.g. the calculator canvas).")]
        public GameObject panel;

        [Tooltip("Small text above the display that shows the pending operation.")]
        public Text pendingDisplay;

        double accumulator;
        string pendingOp;
        string entry = "0";
        bool startNewEntry = true;

        void Start() => Refresh();

        public void Toggle()
        {
            if (panel != null)
                panel.SetActive(!panel.activeSelf);
        }

        public void Show(bool visible)
        {
            if (panel != null)
                panel.SetActive(visible);
        }

        public void PressDigit(int digit)
        {
            if (startNewEntry || entry == "0")
            {
                entry = digit.ToString(CultureInfo.InvariantCulture);
                startNewEntry = false;
            }
            else if (entry.Length < 12)
            {
                entry += digit.ToString(CultureInfo.InvariantCulture);
            }
            Refresh();
        }

        public void PressDecimal()
        {
            if (startNewEntry)
            {
                entry = "0.";
                startNewEntry = false;
            }
            else if (!entry.Contains("."))
            {
                entry += ".";
            }
            Refresh();
        }

        /// <param name="op">One of "+", "-", "*", "/".</param>
        public void PressOperator(string op)
        {
            if (!startNewEntry || pendingOp == null)
                ApplyPending();
            pendingOp = op;
            startNewEntry = true;
            Refresh();
        }

        public void PressEquals()
        {
            ApplyPending();
            pendingOp = null;
            startNewEntry = true;
            Refresh();
        }

        public void PressClear()
        {
            accumulator = 0;
            pendingOp = null;
            entry = "0";
            startNewEntry = true;
            Refresh();
        }

        void ApplyPending()
        {
            if (!double.TryParse(entry, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                PressClear();
                return;
            }

            switch (pendingOp)
            {
                case "+": accumulator += value; break;
                case "-": accumulator -= value; break;
                case "*": accumulator *= value; break;
                case "/":
                    if (System.Math.Abs(value) < double.Epsilon)
                    {
                        entry = "Error";
                        accumulator = 0;
                        pendingOp = null;
                        startNewEntry = true;
                        return;
                    }
                    accumulator /= value;
                    break;
                default: accumulator = value; break;
            }
            entry = accumulator.ToString("G10", CultureInfo.InvariantCulture);
        }

        void Refresh()
        {
            if (display != null)
                display.text = entry;
            if (pendingDisplay != null)
                pendingDisplay.text = pendingOp == null
                    ? ""
                    : accumulator.ToString("G10", CultureInfo.InvariantCulture) + " " + Pretty(pendingOp);
        }

        static string Pretty(string op) => op switch
        {
            "*" => "×",
            "/" => "÷",
            "-" => "−",
            _ => op
        };
    }
}
