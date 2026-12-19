using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XmlCompareLib
{
    public class CommdLineOptions
    {
        Dictionary<string, string> opts = new Dictionary<string, string>();
        // Preserve argv boundaries, including hyphens and spaces in storyboard names.
        public bool TryInitForgePilot(string[] args)
        {
            if (args.Length % 2 != 0) return false;
            for (int i = 0; i < args.Length; i += 2)
            {
                if (!args[i].StartsWith("-") || opts.ContainsKey(args[i])) return false;
                opts.Add(args[i], args[i + 1]);
            }
            return true;
        }

        public void init(string[] args)
        {
            string tmpStr = "";

            foreach (string word in args)
            {
                tmpStr += word + " ";
            }

            string[] pairs = tmpStr.Split(new char[] { '-' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string pairStr in pairs)
            {
                string[] pair = pairStr.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (pair.Length == 1)
                    opts.Add("-" + pair[0].Trim(), null);
                else
                    opts.Add("-" + pair[0].Trim(), pair[1].Trim());
            }
        }

        public void init(string[] args, int t)
        {
            string tmpStr = "";

            foreach (string word in args)
            {
                tmpStr += word + " ";
            }

            string[] pairs = tmpStr.Split(new char[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
            
            foreach (string pairStr in pairs)
            {
                string[] pair = pairStr.Split(new char[] { ' ' }, 2);
                if (pair.Length == 1)
                    opts.Add("-" + pair[0].Trim(), null);
                else
                    opts.Add("-" + pair[0].Trim(), pair[1].Trim());
            }
        }

        public string GetOptionStringValue(string option)
        {
            string value = "";

            if (opts.ContainsKey(option))
                value = opts[option];

            return value;
        }

        public bool GetOptionBooleanValue(string option)
        {
            bool value = false;

            if (opts.ContainsKey(option))
            {
                string tmpV = opts[option];
                if (bool.TryParse(tmpV, out value))
                {
                    return value;
                }
                return false;
            }

            return value;
        }

        


    }
}
