import { Link } from "react-router-dom";

export default function Brand() {
  return (
    <Link to="/" className="brand">
      <img src="/brand/logo.png" alt="" />
      <span>
        Orça<span className="green">í</span>
        <small>by JKLG Labs</small>
      </span>
    </Link>
  );
}
